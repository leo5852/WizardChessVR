using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using WizardChess.Audio;
using WizardChess.Core;
using WizardChess.Player;
using WizardChess.UI;

namespace WizardChess.Command
{
    /// <summary>기물별 아이콘. 비워 둔 칸은 원판 + 글자로 그린다.</summary>
    [Serializable]
    public class PieceIconSet
    {
        public Sprite King, Queen, Rook, Bishop, Knight, Pawn;

        public Sprite Get(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return King;
                case PieceType.Queen: return Queen;
                case PieceType.Rook: return Rook;
                case PieceType.Bishop: return Bishop;
                case PieceType.Knight: return Knight;
                case PieceType.Pawn: return Pawn;
                default: return null;
            }
        }
    }

    /// <summary>
    /// 지휘 모드 팝업: 왼쪽 상태 · 가운데 큰 2D 보드 · 오른쪽 확정/취소와 새 게임/기권. 모서리가 둥글고 보는 사람 쪽으로 살짝 휜다.
    /// </summary>
    /// <remarks>
    /// <para>UI는 실행할 때 코드로 만든다(씬에는 이 컴포넌트 하나만 둔다). 상태는 CommandMode가 갖고, 여기서는 그리기만 한다.</para>
    /// <para>왼손 X(키보드 F7)로 열고 닫는다. 열 때 머리 앞 아래쪽에 비스듬히 놓인다.</para>
    /// <para>휠 때는 CurvedUIRaycaster 하나가 XR 레이와 에디터 마우스를 모두 받는다(씬의 XRUIInputModule 사용).
    /// 평평하게 두면(curveRadius ≤ 0) 기본 GraphicRaycaster와 TrackedDeviceGraphicRaycaster를 쓴다.</para>
    /// </remarks>
    [RequireComponent(typeof(CommandMode))]
    public class CommandPanel : MonoBehaviour
    {
        // ───────────────────────── 설정 ─────────────────────────

        [Tooltip("한글이 들어 있는 TMP 폰트 (NotoSansKR-Regular SDF). 비우면 TMP 기본 폰트라 한글이 깨짐")]
        [SerializeField] TMP_FontAsset font;
        [SerializeField] PieceIconSet whiteIcons = new PieceIconSet();
        [SerializeField] PieceIconSet blackIcons = new PieceIconSet();

        [Header("배치")]
        [SerializeField] bool showOnStart = false;
        [Tooltip("머리에서 패널 가운데까지 앞쪽 거리(m)")]
        [SerializeField] float distance = 0.85f;
        [Tooltip("눈높이 기준 패널 중심 높이(m). 음수면 아래")]
        [SerializeField] float heightOffset = -0.2f;
        [Tooltip("패널 윗부분을 뒤로 눕히는 각도")]
        [SerializeField] float tiltDegrees = 15f;
        [Tooltip("UI 1픽셀 = 몇 m. 0.0008이면 패널이 약 97×51cm")]
        [SerializeField] float metersPerPixel = 0.0008f;
        [Tooltip("휘는 원통의 반지름(m). 작을수록 많이 휜다. 0 이하면 평평한 패널")]
        [SerializeField] float curveRadius = 1.1f;
        [Tooltip("3D 기물이나 보드에 가려지지 않게 패널을 항상 위에 그린다 (탑승해서 기물이 클 때 필요)")]
        [SerializeField] bool alwaysOnTop = true;

        [Header("길게 눌러 탑승 교체 (기획 #4·#6)")]
        [Tooltip("이만큼 누르고 있으면 그 기물로 갈아탄다 (초)")]
        [SerializeField] float longPressSeconds = 1f;
        [Tooltip("이보다 짧게 누르면 원을 보이지 않는다 (보통 클릭에 원이 번쩍이지 않게)")]
        [SerializeField] float longPressShowAfter = 0.15f;
        [SerializeField] Color longPressColor = new Color(0.35f, 0.65f, 1f, 0.8f);

        [Header("색")]
        [SerializeField] Color panelColor = new Color(0.12f, 0.1f, 0.09f, 0.94f);
        [SerializeField] Color cardColor = new Color(1f, 1f, 1f, 0.06f);
        [SerializeField] Color lightSquareColor = new Color(0.93f, 0.87f, 0.73f);
        [SerializeField] Color darkSquareColor = new Color(0.55f, 0.38f, 0.24f);
        [SerializeField] Color lastMoveColor = new Color(0.85f, 0.8f, 0.35f);
        [SerializeField] Color selectedColor = new Color(1f, 0.82f, 0.2f);
        [SerializeField] Color targetColor = new Color(0.25f, 0.65f, 0.3f);
        [SerializeField] Color pendingColor = new Color(0.35f, 0.7f, 1f);
        [SerializeField] Color checkColor = new Color(0.9f, 0.3f, 0.3f);
        [SerializeField] Color whitePieceColor = new Color(0.97f, 0.95f, 0.9f);
        [SerializeField] Color blackPieceColor = new Color(0.13f, 0.13f, 0.16f);

        // ───────────────────────── 레이아웃 (픽셀) ─────────────────────────

        // 가운데 보드 틀(572) + 양옆 칸(270) + 사이 간격(24) + 바깥 여백(24)
        const float Width = 1210f, Height = 640f;
        const float Cell = 64f;
        const float BoardSize = Cell * 8f;
        const float FrameTop = 44f, FrameWidth = BoardSize + 60f, FrameHeight = 552f;
        const float BoardTop = FrameTop + 12f;   // 위에서 보드까지
        const float ColumnWidth = 270f;
        const float ColumnX = FrameWidth / 2f + 24f + ColumnWidth / 2f;   // 가운데에서 양옆 칸 중심까지
        const float ButtonWidth = 230f;
        const float PanelRadius = 40f, CardRadius = 24f, FrameRadius = 18f, ButtonRadius = 14f;
        const float ResignConfirmSeconds = 3f;

        // ───────────────────────── 만든 UI ─────────────────────────

        CommandMode mode;
        VoiceCommand voice;   // 없어도 된다
        GameObject panelRoot;
        Canvas canvas;
        TMP_Text statusText, lastMoveText, infoText, pendingText, resignLabel, voiceText;
        Button confirmButton, cancelButton, resignButton;
        readonly CellView[,] cells = new CellView[8, 8];   // 화면 위치 [열, 행], 행 0이 위
        GameObject promotionLayer;            // 승진 기물 고르기: 보드를 어둡게 덮고 그 위에 보기 네 개
        RectTransform promotionStrip;
        readonly CellView[] promotionViews = new CellView[4];   // CommandMode.PromotionChoices 순서
        Vector2 promotionStripAt = new Vector2(float.NaN, float.NaN);
        Sprite circleSprite, roundedSprite;
        bool curved;
        InputAction toggleAction, backAction;
        WitVoiceInput mic;
        float resignArmedUntil = -1f;
        bool dirty = true;
        Material imageMaterial, textMaterial;   // alwaysOnTop일 때 깊이 검사를 끈 재질

        // 탑승 연결 (개발 1)
        PlayerBoarding boarding;
        BoardInputAdapter boardInput;
        int holdCol = -1, holdRow = -1;
        float holdStart;
        bool holdCanSwap, holdWarned;
        bool suppressNextClick;   // 길게 누르기를 마친 뒤 손을 뗄 때 오는 클릭은 버린다

        class CellView
        {
            public Image Square, Ring, Disc, Icon, Dot;
            public Image Hold;   // 길게 누르기 원 (차오름)
            public TMP_Text Letter;
        }

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        // ───────────────────────── 수명 ─────────────────────────

        void Awake()
        {
            mode = GetComponent<CommandMode>();
            voice = GetComponent<VoiceCommand>();
            mic = GetComponent<WitVoiceInput>();
            boarding = FindAnyObjectByType<PlayerBoarding>();
            boardInput = FindAnyObjectByType<BoardInputAdapter>();
            circleSprite = MakeCircleSprite(64);
            roundedSprite = MakeRoundedSprite(128, RoundedSpriteRadius);
            Build();
            panelRoot.SetActive(false);

            // 기획 #6 컨트롤러 입력 매핑: 왼손 Y = 지휘 패널 열기·닫기, 오른손 B = 한 단계 전으로 (왼손 X는 다시 듣기)
            toggleAction = new InputAction("CommandPanelToggle", InputActionType.Button);
            toggleAction.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");
            toggleAction.AddBinding("<Keyboard>/f7");
            backAction = new InputAction("CommandPanelBack", InputActionType.Button);
            backAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
            backAction.AddBinding("<Keyboard>/f9");
        }

        void OnEnable()
        {
            mode.Changed += MarkDirty;
            if (voice != null) { voice.Heard += OnVoiceHeard; voice.StateChanged += MarkDirty; }
            toggleAction.performed += OnToggle;
            toggleAction.Enable();
            backAction.performed += OnBack;
            backAction.Enable();
            if (boardInput != null) boardInput.ClickHandler = HandleBoardClick;
        }

        void OnDisable()
        {
            mode.Changed -= MarkDirty;
            if (voice != null) { voice.Heard -= OnVoiceHeard; voice.StateChanged -= MarkDirty; }
            toggleAction.performed -= OnToggle;
            toggleAction.Disable();
            backAction.performed -= OnBack;
            backAction.Disable();
            if (boardInput != null && boardInput.ClickHandler == HandleBoardClick) boardInput.ClickHandler = null;
            CancelHold();
        }

        void OnDestroy()
        {
            toggleAction?.Dispose();
            backAction?.Dispose();
            // 코드로 만든 재질·텍스처는 씬과 함께 정리되지 않으므로 직접 지운다
            if (imageMaterial != null) Destroy(imageMaterial);
            if (textMaterial != null) Destroy(textMaterial);
            if (circleSprite != null) { Destroy(circleSprite.texture); Destroy(circleSprite); }
            if (roundedSprite != null) { Destroy(roundedSprite.texture); Destroy(roundedSprite); }
        }

        void Start()
        {
            if (showOnStart) Open();
        }

        void Update()
        {
            if (!IsOpen) return;
            UpdateHold();
            // 기권 확인 시간이 지나면 버튼 글자를 되돌린다
            if (resignArmedUntil > 0f && Time.unscaledTime > resignArmedUntil)
            {
                resignArmedUntil = -1f;
                dirty = true;
            }
            if (dirty) Refresh();
        }

        // ───────────────────────── 열기·닫기 ─────────────────────────

        public void Toggle()
        {
            if (IsOpen) Close(); else Open();
        }

        /// <summary>머리 앞에 패널을 놓고 연다.</summary>
        public void Open()
        {
            PlaceInFrontOfHead();
            panelRoot.SetActive(true);
            suppressNextClick = false;
            dirty = true;
            Refresh();
        }

        public void Close()
        {
            panelRoot.SetActive(false);
            resignArmedUntil = -1f;
            CancelHold();
        }

        /// <summary>
        /// 지금은 패널 입력을 받지 않는다: 캡처 연출 중(기획 #6 "A·B·Y 무시"), 블링크 중(#3 "입력을 받지 않음"),
        /// 탑승 기물을 고르는 중(고르기 전에는 내 턴이 시작되지 않는다, #4).
        /// </summary>
        bool InputBlocked => CaptureCinematic.IsPlaying || GamePause.IsPaused   // 일시정지 중
                             || WizardChess.Lobby.LobbyMenu.IsShowing || WizardChess.Lobby.LobbyPieces.IsArriving || WizardChess.Lobby.LobbyEnvironment.IsTransitioning   // 대기 공간·기물 내려앉는 중
                             || (boarding != null && (boarding.IsTransitioning || boarding.IsSelecting));

        void OnToggle(InputAction.CallbackContext _)
        {
            if (InputBlocked) return;
            Toggle();
        }

        // 패널이 열려 있을 때(지휘 중)만 받는다. 본인 이동에서 B는 아무 일도 하지 않는다 (기획 #6)
        void OnBack(InputAction.CallbackContext _)
        {
            if (IsOpen && !InputBlocked) mode.Back();
        }

        // ───────────────────────── 실제 보드 클릭 (기획 #3·#6) ─────────────────────────

        /// <summary>
        /// 실제 보드 클릭. 바로 두지 않고 패널과 같은 흐름(지정 → 칸 → 영창·진행 버튼)으로 처리한다.
        /// 본인 이동 중(패널 닫힘)에 아군 기물을 클릭하면 패널이 열리며 그 기물이 지정된다. 아군이 아닌 칸은 반응하지 않는다.
        /// </summary>
        bool HandleBoardClick(int x, int y)
        {
            if (InputBlocked) return true;
            if (!IsOpen)
            {
                Piece piece = mode.Flow.GetPiece(x, y);
                bool ally = !piece.IsEmpty && piece.Color == mode.Flow.PlayerColor;
                if (!ally || mode.IsBoardedSquare(x, y))
                {
                    // 빈 칸·상대 기물·내 자리: 그 칸으로 순간이동 (본인 이동, 12-10 기획 변경). 수는 A로 확정
                    if (boarding != null) boarding.TryTeleportTo(x, y);
                    return true;
                }
                Open();
            }
            mode.ClickSquare(x, y);
            return true;
        }

        // ───────────────────────── 길게 눌러 탑승 교체 (기획 #4·#6) ─────────────────────────

        void OnCellDown(int col, int row)
        {
            CancelHold();
            if (boarding == null || InputBlocked) return;
            BoardSquare(col, row, mode.Flow.PlayerColor == PieceColor.Black, out int x, out int y);
            Piece piece = mode.Flow.GetPiece(x, y);
            if (piece.IsEmpty || piece.Color != mode.Flow.PlayerColor) return;
            holdCol = col;
            holdRow = row;
            holdStart = Time.unscaledTime;
            holdWarned = false;
            // 폰·지금 탄 기물·이미 갈아탄 턴이면 원이 차지 않는다
            holdCanSwap = boarding.WhyCannotSwap(x, y) == null;
        }

        void OnCellReleased(int col, int row)
        {
            if (col == holdCol && row == holdRow) CancelHold();
        }

        void CancelHold()
        {
            if (holdCol >= 0 && cells[holdCol, holdRow] != null && cells[holdCol, holdRow].Hold != null)
                cells[holdCol, holdRow].Hold.enabled = false;
            holdCol = holdRow = -1;
        }

        void UpdateHold()
        {
            if (holdCol < 0) return;
            if (InputBlocked) { CancelHold(); return; }
            float t = (Time.unscaledTime - holdStart) / Mathf.Max(0.1f, longPressSeconds);
            BoardSquare(holdCol, holdRow, mode.Flow.PlayerColor == PieceColor.Black, out int x, out int y);

            if (!holdCanSwap)
            {
                // 이번 턴에 이미 갈아탔으면 원 없이 안내만 (기획 #4). 폰·지금 탄 기물은 아무 반응 없음
                if (t >= 1f && !holdWarned)
                {
                    holdWarned = true;
                    if (boarding.SwapUsedThisTurn && boarding.Hint != null)
                        boarding.Hint.Show("이번 턴에는 이미 갈아탔습니다", 1.5f, HintStyle.Muted);
                    suppressNextClick = true;
                }
                return;
            }

            Image ring = cells[holdCol, holdRow].Hold;
            ring.enabled = t * longPressSeconds >= longPressShowAfter;
            ring.fillAmount = Mathf.Clamp01(t);
            if (t < 1f) return;

            // 원이 다 찼다: 갈아탄다. 블링크가 시작되며 패널이 닫힌다 (PlayerBoarding)
            CancelHold();
            suppressNextClick = true;
            mode.Cancel();
            boarding.TrySwap(x, y);
        }

        void PlaceInFrontOfHead()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform head = cam.transform;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
            forward.Normalize();

            panelRoot.transform.position = head.position + forward * distance + Vector3.up * heightOffset;
            // 캔버스는 +Z 쪽에서 보이므로 머리에서 패널 방향을 앞으로 둔다. X축으로 눕혀 위가 멀어지게.
            panelRoot.transform.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(tiltDegrees, 0f, 0f);
            if (canvas.worldCamera == null) canvas.worldCamera = cam;
        }

        // ───────────────────────── 그리기 ─────────────────────────

        void MarkDirty() => dirty = true;
        void OnVoiceHeard(string phrase, VoiceResult result) => dirty = true;

        void Refresh()
        {
            dirty = false;
            GameFlow flow = mode.Flow;
            bool flip = flow.PlayerColor == PieceColor.Black;   // 내 진영이 아래로 오게

            Vector2Int kingInCheck = new Vector2Int(-1, -1);
            if (flow.IsGameStarted && flow.IsInCheck(flow.SideToMove)) kingInCheck = FindKing(flow, flow.SideToMove);

            Move? last = mode.LastMove;
            Move? pending = mode.PendingMove;

            for (int col = 0; col < 8; col++)
                for (int row = 0; row < 8; row++)
                {
                    BoardSquare(col, row, flip, out int x, out int y);
                    CellView v = cells[col, row];

                    Color square = (x + y) % 2 == 0 ? darkSquareColor : lightSquareColor;
                    if (last.HasValue && ((last.Value.FromX == x && last.Value.FromY == y) || (last.Value.ToX == x && last.Value.ToY == y)))
                        square = Color.Lerp(square, lastMoveColor, 0.5f);
                    if (x == kingInCheck.x && y == kingInCheck.y) square = checkColor;
                    if (mode.HasSelection && mode.Selected.x == x && mode.Selected.y == y) square = selectedColor;
                    if (pending.HasValue && pending.Value.ToX == x && pending.Value.ToY == y) square = pendingColor;
                    if (mode.IsChoosingPromotion && mode.PromotionSquare.x == x && mode.PromotionSquare.y == y) square = pendingColor;
                    v.Square.color = square;

                    Piece piece = flow.GetPiece(x, y);
                    DrawPiece(v, piece);

                    // 갈 수 있는 칸: 빈 칸은 점, 잡는 칸은 테두리 색으로
                    bool isTarget = !pending.HasValue && !mode.IsChoosingPromotion && IsTarget(x, y);
                    v.Dot.enabled = isTarget;
                    if (isTarget) v.Dot.rectTransform.sizeDelta = piece.IsEmpty ? new Vector2(20, 20) : new Vector2(Cell - 6, Cell - 6);
                    v.Dot.color = piece.IsEmpty ? new Color(targetColor.r, targetColor.g, targetColor.b, 0.85f)
                                                : new Color(targetColor.r, targetColor.g, targetColor.b, 0.45f);
                }

            statusText.text = StatusLine(flow);
            lastMoveText.text = last.HasValue
                ? "마지막 수: " + Board.SquareName(last.Value.FromX, last.Value.FromY) + " → " + Board.SquareName(last.Value.ToX, last.Value.ToY)
                : "";
            pendingText.text = PendingLine(flow);
            if (voiceText != null) voiceText.text = VoiceLine();
            infoText.text = flow.IsGameStarted
                ? "당신: " + (flow.PlayerColor == PieceColor.White ? "백" : "흑") + "  ·  상대: AI"
                : "";
            UpdateCoordinateLabels();
            RefreshPromotion(flow, flip);

            confirmButton.interactable = mode.CanConfirm || (mode.IsChoosingPromotion && flow.IsPlayerTurn);
            cancelButton.interactable = mode.HasSelection || pending.HasValue || mode.IsChoosingPromotion;
            resignButton.interactable = flow.IsGameStarted && !flow.IsGameOver;
            if (!resignButton.interactable) resignArmedUntil = -1f;
            resignLabel.text = resignArmedUntil > 0f ? "정말 기권?" : "기권";
        }

        void DrawPiece(CellView v, Piece piece)
        {
            if (piece.IsEmpty)
            {
                v.Ring.enabled = v.Disc.enabled = v.Icon.enabled = false;
                v.Letter.text = "";
                return;
            }
            bool white = piece.Color == PieceColor.White;
            Sprite icon = (white ? whiteIcons : blackIcons).Get(piece.Type);
            if (icon != null)
            {
                v.Icon.enabled = true;
                v.Icon.sprite = icon;
                v.Ring.enabled = v.Disc.enabled = false;
                v.Letter.text = "";
                return;
            }
            v.Icon.enabled = false;
            v.Ring.enabled = v.Disc.enabled = true;
            v.Disc.color = white ? whitePieceColor : blackPieceColor;
            v.Ring.color = white ? blackPieceColor : whitePieceColor;
            v.Letter.color = white ? blackPieceColor : whitePieceColor;
            v.Letter.text = Letter(piece.Type);
        }

        // 승진 칸이 있는 열에 보기 네 개를 세로로 편다. 승진 칸이 위 끝이면 아래로, 아래 끝이면 위로.
        void RefreshPromotion(GameFlow flow, bool flip)
        {
            bool show = mode.IsChoosingPromotion;
            promotionLayer.SetActive(show);
            if (!show) return;

            Vector2Int target = mode.PromotionSquare;
            // 보드 칸 → 화면 칸 (BoardSquare의 반대)
            int col = flip ? 7 - target.x : target.x;
            int row = flip ? target.y : 7 - target.y;
            bool down = row < 4;
            float pad = 6f;
            promotionStrip.sizeDelta = new Vector2(Cell + pad * 2f, Cell * 4f + pad * 2f);
            float top = down ? row * Cell : (row - 3) * Cell;
            promotionStrip.anchoredPosition = new Vector2(col * Cell - pad, -top + pad);

            for (int i = 0; i < promotionViews.Length; i++)
            {
                int slot = down ? i : 3 - i;   // 첫 보기(퀸)가 늘 승진 칸에 오게
                var rt = promotionViews[i].Square.rectTransform;
                rt.anchoredPosition = new Vector2(pad, -pad - slot * Cell);
                DrawPiece(promotionViews[i], new Piece(CommandMode.PromotionChoices[i], flow.PlayerColor));
            }

            // 휜 캔버스는 정점을 놓인 자리에 맞춰 휘므로, 켜진 채로 자리만 옮기면 다시 휘게 해야 한다
            if (curved && promotionStrip.anchoredPosition != promotionStripAt)
            {
                foreach (var g in promotionStrip.GetComponentsInChildren<Graphic>()) g.SetVerticesDirty();
                foreach (var t in promotionStrip.GetComponentsInChildren<TMP_Text>()) t.havePropertiesChanged = true;
            }
            promotionStripAt = promotionStrip.anchoredPosition;
        }

        bool IsTarget(int x, int y)
        {
            foreach (Move m in mode.LegalMoves)
                if (m.ToX == x && m.ToY == y) return true;
            return false;
        }

        string StatusLine(GameFlow flow)
        {
            if (!flow.IsGameStarted) return "새 게임을\n시작하세요";
            if (flow.IsGameOver)
            {
                string outcome = flow.Result == GameResult.WhiteWins ? "백 승리"
                               : flow.Result == GameResult.BlackWins ? "흑 승리" : "무승부";
                return outcome + "\n<size=75%>" + BoardView.EndReasonText(flow.EndReason) + "</size>";
            }
            string side = flow.SideToMove == PieceColor.White ? "백" : "흑";
            string who = flow.SideToMove == flow.PlayerColor ? "당신" : "AI 생각 중...";
            string check = flow.IsInCheck(flow.SideToMove) ? "  <color=#FF7A6E>체크!</color>" : "";
            return side + " 차례" + check + "\n<size=75%>" + who + " · " + flow.FullmoveNumber + "수째</size>";
        }

        string PendingLine(GameFlow flow)
        {
            if (mode.PendingMove.HasValue) return mode.Describe(mode.PendingMove.Value) + "\n<size=80%>영창 문장을 읽으면 확정돼요</size>";
            if (mode.IsChoosingPromotion)
            {
                Vector2Int t = mode.PromotionSquare;
                return "폰 " + Board.SquareName(mode.Selected.x, mode.Selected.y) + " → " + Board.SquareName(t.x, t.y)
                       + "\n<size=80%>승진할 기물을 고르세요</size>";
            }
            if (mode.HasSelection)
            {
                Piece p = flow.GetPiece(mode.Selected.x, mode.Selected.y);
                return CommandMode.PieceName(p.Type) + " " + Board.SquareName(mode.Selected.x, mode.Selected.y) + ": 갈 칸을 고르세요";
            }
            if (flow.IsPlayerTurn) return "움직일 기물을 고르세요";
            return "";
        }

        string VoiceLine()
        {
            if (voice == null) return "";
            string expected = voice.ExpectedLine;

            // 아랫줄: 듣는 중 > 엔진 알림 > 지난 결과 > 안내 순. 읽을 대사는 듣는 중에도 윗줄에 남긴다 (보면서 읽어야 하니까)
            string status;
            if (voice.IsListening)
                status = "<color=#9FD8FF>듣는 중…</color>" + (voice.PartialPhrase.Length > 0 ? "\n<size=80%>\"" + voice.PartialPhrase + "\"</size>" : "");
            else if (voice.EngineMessage.Length > 0)
                status = "<size=80%><color=#FFB36E>" + voice.EngineMessage + "</color></size>";
            // 지난 결과는 같은 대사를 읽던 중이었거나 읽을 대사가 없을 때만 보여 준다 (새 수 밑에 지난 "확정"이 남지 않게)
            else if (voice.HasHeard && (expected.Length == 0 || voice.LastLine == expected))
            {
                string color = voice.LastResult == VoiceResult.Confirmed ? "#9FD8FF" : "#FFB36E";
                status = "<size=80%>\"" + voice.LastPhrase + "\"\n<color=" + color + ">→ " + VoiceCommand.Describe(voice.LastResult) + "</color></size>";
            }
            else if (expected.Length > 0)
                status = "<size=80%>소리 내어 읽으면 확정돼요</size>";
            else
                status = "<size=85%>수를 고르면 영창 문장이 떠요</size>";

            if (expected.Length == 0) return status;
            string line = "<color=#FFE08A><b>" + expected + "</b></color>";
            if (voice.ExpectsPromotionPiece) line += "\n<size=75%>끝 기물: Queen · Knight · Rook · Bishop</size>";
            return line + "\n" + status;
        }

        static Vector2Int FindKing(GameFlow flow, PieceColor color)
        {
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = flow.GetPiece(x, y);
                    if (p.Type == PieceType.King && p.Color == color) return new Vector2Int(x, y);
                }
            return new Vector2Int(-1, -1);
        }

        static string Letter(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return "K";
                case PieceType.Queen: return "Q";
                case PieceType.Rook: return "R";
                case PieceType.Bishop: return "B";
                case PieceType.Knight: return "N";
                case PieceType.Pawn: return "P";
                default: return "";
            }
        }

        // 화면 칸(열, 행; 행 0이 위) → 보드 칸. 백이면 8랭크가 위, 흑이면 1랭크가 위.
        static void BoardSquare(int col, int row, bool flip, out int x, out int y)
        {
            if (flip) { x = 7 - col; y = row; }
            else { x = col; y = 7 - row; }
        }

        // ───────────────────────── 버튼 처리 ─────────────────────────

        void OnCellClicked(int col, int row)
        {
            if (suppressNextClick) { suppressNextClick = false; return; }
            if (InputBlocked) return;
            BoardSquare(col, row, mode.Flow.PlayerColor == PieceColor.Black, out int x, out int y);
            mode.ClickSquare(x, y);
        }

        // 영창 없이 진행: 승진 기물을 고르는 중이면 문장대로 퀸으로 승진하고 확정한다 (VoiceCommand가 없어도 같게)
        void ProceedWithoutChant()
        {
            if (voice != null) { voice.ProceedWithoutChant(); return; }
            if (mode.IsChoosingPromotion && !mode.ChoosePromotion(PieceType.Queen)) return;
            mode.Confirm();
        }

        void OnResignClicked()
        {
            // 만료 처리는 패널이 열린 동안의 Update에만 있으므로 여기서 기한을 직접 본다
            if (resignArmedUntil > 0f && Time.unscaledTime <= resignArmedUntil)
            {
                resignArmedUntil = -1f;
                mode.Flow.Resign();
            }
            else
            {
                resignArmedUntil = Time.unscaledTime + ResignConfirmSeconds;
            }
            dirty = true;
        }

        void OnNewGame(PieceColor color)
        {
            resignArmedUntil = -1f;
            mode.Cancel();
            mode.Flow.StartNewGame(color);
            dirty = true;
        }

        // ───────────────────────── UI 만들기 ─────────────────────────

        void Build()
        {
            panelRoot = new GameObject("CommandPanelCanvas", typeof(RectTransform));
            panelRoot.transform.SetParent(transform, false);
            canvas = panelRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            panelRoot.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            var rootRect = (RectTransform)panelRoot.transform;
            rootRect.sizeDelta = new Vector2(Width, Height);
            rootRect.localScale = Vector3.one * metersPerPixel;

            curved = curveRadius > 0f;
            if (curved)
            {
                panelRoot.AddComponent<CurvedCanvas>().Radius = curveRadius / metersPerPixel;
                panelRoot.AddComponent<CurvedUIRaycaster>();             // XR 레이 + 에디터 마우스
            }
            else
            {
                panelRoot.AddComponent<GraphicRaycaster>();                 // 에디터 마우스
                panelRoot.AddComponent<TrackedDeviceGraphicRaycaster>();    // XR 레이
            }

            // 배경: UI 테마(UiTheme)가 있으면 양피지 스크롤 그림. 양쪽 두루마리는 늘어나지 않고(9-slice) 패널 양옆에 붙는다
            var theme = WizardChess.UI.UiTheme.Load();
            parchment = theme != null && theme.scrollSprite != null;
            Image bg;
            if (parchment)
            {
                ink = theme.ink;
                cardColor = new Color(ink.r, ink.g, ink.b, 0.08f);
                bg = NewImage("Background", rootRect, Color.white, theme.scrollSprite);
                bg.type = Image.Type.Sliced;
                float spriteHeight = theme.scrollSprite.rect.height;
                float bgHeight = Height * 1.16f;                                   // 양피지 위아래 찢어진 가장자리는 내용 바깥으로
                float roll = theme.spriteRollPixels * bgHeight / spriteHeight;    // 두루마리 폭 (캔버스 픽셀)
                bg.pixelsPerUnitMultiplier = spriteHeight / bgHeight;             // 두루마리가 높이에 맞는 비율로
                var rt = bg.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(Width + 2f * roll + 20f, bgHeight);
                rt.anchoredPosition = Vector2.zero;
            }
            else
            {
                bg = NewRounded("Background", rootRect, panelColor, PanelRadius);
                Stretch(bg.rectTransform);
            }
            bg.raycastTarget = true;   // 패널 어디를 눌러도 뒤의 3D 보드나 물체까지 클릭이 새지 않게

            BuildLeftColumn(rootRect);
            BuildBoard(rootRect);
            BuildRightColumn(rootRect);
        }

        // 왼쪽: 지금 상태
        void BuildLeftColumn(RectTransform root)
        {
            var card = NewRounded("StatusCard", root, cardColor, CardRadius);
            PlaceTop(card.rectTransform, FrameTop, ColumnWidth, FrameHeight, -ColumnX);
            Color dim = new Color(1f, 1f, 1f, 0.55f);

            var header = NewText("Header", root, 20, TextAlignmentOptions.Center, dim);
            header.text = "지휘";
            PlaceTop(header.rectTransform, FrameTop + 20, ButtonWidth, 28, -ColumnX);

            statusText = NewText("Status", root, 34, TextAlignmentOptions.Center, Color.white);
            statusText.textWrappingMode = TextWrappingModes.Normal;
            PlaceTop(statusText.rectTransform, FrameTop + 60, ButtonWidth, 100, -ColumnX);

            lastMoveText = NewText("LastMove", root, 22, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.75f));
            PlaceTop(lastMoveText.rectTransform, FrameTop + 180, ButtonWidth, 30, -ColumnX);

            infoText = NewText("Info", root, 20, TextAlignmentOptions.Center, dim);
            PlaceTop(infoText.rectTransform, FrameTop + 218, ButtonWidth, 28, -ColumnX);

            if (voice != null)
            {
                var voiceHeader = NewText("VoiceHeader", root, 20, TextAlignmentOptions.Center, dim);
                voiceHeader.text = "음성";
                PlaceTop(voiceHeader.rectTransform, FrameTop + 300, ButtonWidth, 28, -ColumnX);

                // 문장 영역을 누르면 다시 듣는다 (기획 #6, 왼손 X와 같다)
                var listenArea = NewRounded("VoiceArea", root, TintFill(new Color(1f, 1f, 1f, 0.04f)), ButtonRadius);
                PlaceTop(listenArea.rectTransform, FrameTop + 330, ButtonWidth + 16, 168, -ColumnX);
                listenArea.raycastTarget = true;
                var listenButton = listenArea.gameObject.AddComponent<Button>();
                listenButton.targetGraphic = listenArea;
                listenButton.navigation = new Navigation { mode = Navigation.Mode.None };
                listenButton.onClick.AddListener(() => { if (mic != null) mic.StartTalking(); });

                voiceText = NewText("Voice", root, 21, TextAlignmentOptions.Top, new Color(1f, 1f, 1f, 0.85f));
                voiceText.textWrappingMode = TextWrappingModes.Normal;
                PlaceTop(voiceText.rectTransform, FrameTop + 334, ButtonWidth, 160, -ColumnX);
            }

            var hint = NewText("Hint", root, 18, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.4f));
            hint.text = "왼손 Y 패널 · X 다시 듣기\n오른손 B 뒤로";
            hint.textWrappingMode = TextWrappingModes.Normal;
            PlaceTop(hint.rectTransform, FrameTop + FrameHeight - 56, ButtonWidth, 46, -ColumnX);
        }

        // 오른쪽: 고른 수 확정 · 게임 버튼
        void BuildRightColumn(RectTransform root)
        {
            var card = NewRounded("ActionCard", root, cardColor, CardRadius);
            PlaceTop(card.rectTransform, FrameTop, ColumnWidth, FrameHeight, ColumnX);
            Color dim = new Color(1f, 1f, 1f, 0.55f);

            var header = NewText("Header", root, 20, TextAlignmentOptions.Center, dim);
            header.text = "고른 수";
            PlaceTop(header.rectTransform, FrameTop + 20, ButtonWidth, 28, ColumnX);

            pendingText = NewText("Pending", root, 24, TextAlignmentOptions.Center, new Color(0.85f, 0.93f, 1f));
            pendingText.textWrappingMode = TextWrappingModes.Normal;
            PlaceTop(pendingText.rectTransform, FrameTop + 54, ButtonWidth, 96, ColumnX);

            // 영창 문장이 뜨면 늘 함께 보인다. 누르면 영창에 성공한 것과 똑같이 확정된다 (기획 #6)
            confirmButton = NewButton("Confirm", root, "영창 없이 진행", new Color(0.2f, 0.5f, 0.85f), 26, out _);
            PlaceTop((RectTransform)confirmButton.transform, FrameTop + 160, ButtonWidth, 80, ColumnX);
            confirmButton.onClick.AddListener(ProceedWithoutChant);
            cancelButton = NewButton("Cancel", root, "취소", new Color(0.35f, 0.33f, 0.31f), 26, out _);
            PlaceTop((RectTransform)cancelButton.transform, FrameTop + 252, ButtonWidth, 54, ColumnX);
            cancelButton.onClick.AddListener(() => mode.Cancel());

            var gameHeader = NewText("GameHeader", root, 20, TextAlignmentOptions.Center, dim);
            gameHeader.text = "게임";
            PlaceTop(gameHeader.rectTransform, FrameTop + 330, ButtonWidth, 28, ColumnX);

            var white = NewButton("NewWhite", root, "새 게임 (백)", new Color(0.3f, 0.28f, 0.25f), 24, out _);
            PlaceTop((RectTransform)white.transform, FrameTop + 364, ButtonWidth, 50, ColumnX);
            white.onClick.AddListener(() => OnNewGame(PieceColor.White));
            var black = NewButton("NewBlack", root, "새 게임 (흑)", new Color(0.3f, 0.28f, 0.25f), 24, out _);
            PlaceTop((RectTransform)black.transform, FrameTop + 424, ButtonWidth, 50, ColumnX);
            black.onClick.AddListener(() => OnNewGame(PieceColor.Black));
            resignButton = NewButton("Resign", root, "기권", new Color(0.6f, 0.22f, 0.2f), 24, out resignLabel);
            PlaceTop((RectTransform)resignButton.transform, FrameTop + 484, ButtonWidth, 50, ColumnX);
            resignButton.onClick.AddListener(OnResignClicked);
        }

        void BuildBoard(RectTransform root)
        {
            var frame = NewRounded("BoardFrame", root, new Color(0f, 0f, 0f, 0.3f), FrameRadius);
            PlaceTop(frame.rectTransform, FrameTop, FrameWidth, FrameHeight);

            var board = new GameObject("Board", typeof(RectTransform)).GetComponent<RectTransform>();
            board.SetParent(root, false);
            PlaceTop(board, BoardTop, BoardSize, BoardSize);

            for (int col = 0; col < 8; col++)
                for (int row = 0; row < 8; row++)
                {
                    int c = col, r = row;   // 람다 캡처용
                    var v = new CellView();

                    v.Square = NewImage("Cell_" + col + "_" + row, board, Color.white);
                    var rt = v.Square.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                    rt.pivot = new Vector2(0, 1);
                    rt.sizeDelta = new Vector2(Cell, Cell);
                    rt.anchoredPosition = new Vector2(col * Cell, -row * Cell);
                    v.Square.raycastTarget = true;

                    var button = v.Square.gameObject.AddComponent<Button>();

                    button.onClick.AddListener(Sound.Click);
                    button.targetGraphic = v.Square;
                    var colors = button.colors;
                    colors.highlightedColor = new Color(0.85f, 0.85f, 0.85f);
                    colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
                    colors.selectedColor = Color.white;   // 클릭 뒤 선택 색이 남지 않게
                    button.colors = colors;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    button.onClick.AddListener(() => OnCellClicked(c, r));

                    var press = v.Square.gameObject.AddComponent<PanelCellPress>();
                    press.Col = c;
                    press.Row = r;
                    press.Down = OnCellDown;
                    press.Released = OnCellReleased;

                    // 길게 누르기 원: 기물 뒤에서 위부터 시계 방향으로 차오른다
                    v.Hold = NewImage("Hold", rt, longPressColor, circleSprite);
                    Center(v.Hold.rectTransform, Cell - 4);
                    v.Hold.type = Image.Type.Filled;
                    v.Hold.fillMethod = Image.FillMethod.Radial360;
                    v.Hold.fillOrigin = (int)Image.Origin360.Top;
                    v.Hold.fillClockwise = true;
                    v.Hold.fillAmount = 0f;
                    v.Hold.enabled = false;

                    v.Dot = NewImage("Target", rt, targetColor, circleSprite);
                    Center(v.Dot.rectTransform, 20);
                    BuildPieceGraphics(v, rt);

                    cells[col, row] = v;
                }

            // 좌표 글자는 진영에 따라 바뀌므로 Refresh에서 채운다
            fileLabels = new TMP_Text[8];
            rankLabels = new TMP_Text[8];
            for (int i = 0; i < 8; i++)
            {
                fileLabels[i] = NewText("File" + i, board, 18, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.6f));
                var f = fileLabels[i].rectTransform;
                f.anchorMin = f.anchorMax = new Vector2(0, 1);
                f.pivot = new Vector2(0.5f, 1f);
                // 보드 아래 여백(약 28px)에 a~h를 적는다. 칸이 글꼴보다 낮으면 TMP가 글자를 통째로 숨기므로 넘쳐도 그리게 둔다
                f.sizeDelta = new Vector2(Cell, 26);
                f.anchoredPosition = new Vector2(i * Cell + Cell / 2f, -BoardSize - 1f);
                fileLabels[i].overflowMode = TextOverflowModes.Overflow;

                rankLabels[i] = NewText("Rank" + i, board, 18, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.6f));
                var rr = rankLabels[i].rectTransform;
                rr.anchorMin = rr.anchorMax = new Vector2(0, 1);
                rr.pivot = new Vector2(1f, 0.5f);
                rr.sizeDelta = new Vector2(22, Cell);
                rr.anchoredPosition = new Vector2(-5f, -i * Cell - Cell / 2f);
                rankLabels[i].overflowMode = TextOverflowModes.Overflow;
            }

            BuildPromotionPicker(board);
        }

        void BuildPieceGraphics(CellView v, RectTransform rt)
        {
            v.Ring = NewImage("Ring", rt, Color.black, circleSprite);
            Center(v.Ring.rectTransform, 50);
            v.Disc = NewImage("Disc", rt, Color.white, circleSprite);
            Center(v.Disc.rectTransform, 44);
            v.Icon = NewImage("Icon", rt, Color.white);
            Center(v.Icon.rectTransform, 56);
            v.Icon.preserveAspect = true;
            v.Letter = NewText("Letter", rt, 28, TextAlignmentOptions.Center, Color.black);
            v.Letter.fontStyle = FontStyles.Bold;
            Center(v.Letter.rectTransform, 44);
        }

        // 보드 칸보다 나중에 만들어야 위에 그려지고 클릭도 먼저 받는다.
        void BuildPromotionPicker(RectTransform board)
        {
            promotionLayer = new GameObject("PromotionPicker", typeof(RectTransform));
            var layer = (RectTransform)promotionLayer.transform;
            layer.SetParent(board, false);
            Stretch(layer);

            // 보드를 어둡게 덮는다. 빈 곳을 누르면 승진 고르기만 그만두고 기물 선택은 남는다.
            // Linear 색 공간에서는 알파가 밝기에 덜 먹으므로 넉넉히 진하게 (0.72 ≈ 눈에 보이는 밝기 절반)
            var dim = NewImage("Dim", layer, new Color(0f, 0f, 0f, 0.72f));
            Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var dimButton = dim.gameObject.AddComponent<Button>();
            dimButton.onClick.AddListener(Sound.Click);
            dimButton.transition = Selectable.Transition.None;
            dimButton.navigation = new Navigation { mode = Navigation.Mode.None };
            dimButton.onClick.AddListener(() => mode.CancelPromotion());

            var strip = NewRounded("Strip", layer, new Color(0.93f, 0.91f, 0.86f), CardRadius);
            promotionStrip = strip.rectTransform;
            promotionStrip.anchorMin = promotionStrip.anchorMax = new Vector2(0, 1);
            promotionStrip.pivot = new Vector2(0, 1);
            strip.raycastTarget = true;   // 보기 사이 틈을 눌러도 뒤의 Dim으로 새지 않게

            for (int i = 0; i < promotionViews.Length; i++)
            {
                PieceType type = CommandMode.PromotionChoices[i];
                var v = new CellView();
                // 버튼 색 틴트가 이미지 색에 곱해지므로 이미지는 흰색으로 두고 보이는 색은 틴트로만 정한다
                v.Square = NewRounded("Choice_" + type, promotionStrip, Color.white, ButtonRadius);
                var rt = v.Square.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0, 1);
                rt.sizeDelta = new Vector2(Cell, Cell);
                v.Square.raycastTarget = true;

                var button = v.Square.gameObject.AddComponent<Button>();

                button.onClick.AddListener(Sound.Click);
                button.targetGraphic = v.Square;
                var colors = button.colors;
                colors.normalColor = new Color(1f, 1f, 1f, 0f);
                colors.highlightedColor = new Color(0.55f, 0.75f, 1f, 0.6f);
                colors.pressedColor = new Color(0.4f, 0.6f, 0.95f, 0.8f);
                colors.selectedColor = new Color(1f, 1f, 1f, 0f);
                button.colors = colors;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(() => mode.ChoosePromotion(type));

                BuildPieceGraphics(v, rt);
                promotionViews[i] = v;
            }
            promotionLayer.SetActive(false);
        }

        TMP_Text[] fileLabels, rankLabels;

        void UpdateCoordinateLabels()
        {
            bool flip = mode.Flow.PlayerColor == PieceColor.Black;
            for (int i = 0; i < 8; i++)
            {
                BoardSquare(i, i, flip, out int x, out int y);
                fileLabels[i].text = ((char)('a' + x)).ToString();
                rankLabels[i].text = ((char)('1' + y)).ToString();
            }
        }

        Image NewImage(string name, RectTransform parent, Color color, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            if (alwaysOnTop)
            {
                if (imageMaterial == null) imageMaterial = AlwaysOnTop(Graphic.defaultGraphicMaterial);
                img.material = imageMaterial;
            }
            img.color = color;
            img.sprite = sprite;
            img.raycastTarget = false;
            if (curved) go.AddComponent<CurvedMeshEffect>();
            return img;
        }

        // 모서리가 둥근 사각형. 9-slice라 크기가 달라도 모서리 반지름은 radius(픽셀)로 유지된다.
        Image NewRounded(string name, RectTransform parent, Color color, float radius)
        {
            var img = NewImage(name, parent, color, roundedSprite);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = RoundedSpriteRadius / radius;
            return img;
        }

        TMP_Text NewText(string name, RectTransform parent, float size, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            var f = WizardChess.UI.UiTheme.FontOr(font);   // 게임 전체 글꼴 (국립박물관문화재단 클래식)
            if (f != null) t.font = f;
            if (alwaysOnTop)
            {
                if (textMaterial == null) textMaterial = AlwaysOnTop(t.fontSharedMaterial);
                t.fontSharedMaterial = textMaterial;
            }
            t.fontSize = size;
            t.alignment = align;
            t.color = TintText(color);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            if (curved) go.AddComponent<CurvedTextEffect>();
            return t;
        }

        Button NewButton(string name, RectTransform parent, string label, Color color, float fontSize, out TMP_Text labelText)
        {
            var img = NewRounded(name, parent, color, ButtonRadius);
            img.raycastTarget = true;
            var button = img.gameObject.AddComponent<Button>();
            button.onClick.AddListener(Sound.Click);
            button.targetGraphic = img;
            var colors = button.colors;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            colors.selectedColor = Color.white;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            labelText = NewText("Label", img.rectTransform, fontSize, TextAlignmentOptions.Center, Color.white);
            labelText.color = Color.white;   // 색 버튼 위 글자는 양피지여도 흰색
            Stretch(labelText.rectTransform);
            labelText.text = label;
            return button;
        }

        bool parchment;
        Color ink = Color.black;

        /// <summary>양피지 배경이면 밝은 글자·면 색을 잉크 색으로 (투명도는 그대로). 어두운 배경 기준으로 정한 색을 그대로 쓰게 한다</summary>
        Color Tint(Color c)
        {
            if (!parchment || c.r + c.g + c.b < 2.2f) return c;
            return new Color(ink.r, ink.g, ink.b, c.a);
        }

        /// <summary>면(상자)용: 어두운 배경에서 아주 옅게(4%) 쓰던 상자는 양피지에서 안 보이므로 잉크로 조금 진하게</summary>
        Color TintFill(Color c)
        {
            Color t = Tint(c);
            if (parchment && t != c) t.a = Mathf.Max(c.a * 3f, 0.14f);
            return t;
        }

        /// <summary>글자용: 잉크 색으로 바꾸고, 어두운 배경에서 흐리게(반투명) 쓰던 글자는 양피지에서 너무 옅어지므로 진하게</summary>
        Color TintText(Color c)
        {
            Color t = Tint(c);
            if (parchment && t != c) t.a = Mathf.Lerp(c.a, 1f, 0.6f);
            return t;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // 위에서 top 픽셀 아래, 가운데에서 xOffset만큼 옆
        static void PlaceTop(RectTransform rt, float top, float width, float height, float xOffset = 0f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(xOffset, -top);
        }

        static void Center(RectTransform rt, float size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = Vector2.zero;
        }

        // UI 셰이더(UI/Default, TMP SDF)는 깊이 검사를 unity_GUIZTestMode로 정한다. 재질에 Always를 넣으면 가려지지 않는다.
        static Material AlwaysOnTop(Material source)
        {
            var m = new Material(source) { name = source.name + " (Always On Top)" };
            m.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            return m;
        }

        const float RoundedSpriteRadius = 48f;

        // 9-slice용 둥근 사각형 스프라이트. 테두리(border)가 모서리 반지름과 같다.
        static Sprite MakeRoundedSprite(int size, float radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // 둥근 사각형까지의 부호 있는 거리 (안쪽이 음수)
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);   // 가장자리 1px 부드럽게
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                 SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        static Sprite MakeCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = size / 2f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    byte a = (byte)(Mathf.Clamp01(r - d) * 255f);   // 가장자리 1px 부드럽게
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        // ───────────────────────── 디버그 ─────────────────────────

        [Tooltip("디버그 메뉴 \"패널: 다음 수 고르기\"가 차례로 시도하는 UCI 수. 지금 둘 수 있는 첫 수를 고른다")]
        [SerializeField] string debugMoves = "e2e4 d2d4 g1f3 b1c3 f1c4 e7e5 d7d5 g8f6 b8c6 f8c5";

        /// <summary>디버그 메뉴용: 지금 상태를 한 줄로</summary>
        public string DebugDescribe()
        {
            if (IsOpen && dirty) Refresh();   // 로그가 한 프레임 늦은 글자를 보여주지 않게
            return "열림=" + IsOpen + " 선택=" + (mode.HasSelection ? Board.SquareName(mode.Selected.x, mode.Selected.y) : "-")
                   + " 합법수=" + mode.LegalMoves.Count
                   + " 승진고르기=" + (mode.IsChoosingPromotion ? Board.SquareName(mode.PromotionSquare.x, mode.PromotionSquare.y) : "-")
                   + " 대기=" + (mode.PendingMove.HasValue ? mode.PendingMove.Value.ToUci() : "-")
                   + " 확정가능=" + mode.CanConfirm
                   + " | " + statusText.text + " | " + pendingText.text
                   + (voiceText != null ? " | 음성: " + voiceText.text : "");
        }

        /// <summary>
        /// 디버그 메뉴용: debugMoves 중 지금 둘 수 있는 첫 수의 출발 칸과 도착 칸을 패널에서 누른 것처럼 한다.
        /// 승진 수(예: e7e8n)면 승진 보기에서 그 기물도 누른다. 확정은 하지 않는다.
        /// </summary>
        public void DebugPickNextMove()
        {
            foreach (string uci in debugMoves.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (uci.Length < 4) continue;
                int fx = uci[0] - 'a', fy = uci[1] - '1', tx = uci[2] - 'a', ty = uci[3] - '1';
                if (fx < 0 || fx > 7 || fy < 0 || fy > 7) continue;
                PieceType promo = uci.Length >= 5 ? PromotionFromChar(uci[4]) : PieceType.None;
                bool legal = false;
                foreach (Move m in mode.Flow.GetLegalMovesFrom(fx, fy))
                    if (m.ToX == tx && m.ToY == ty && m.Promotion == promo) { legal = true; break; }
                if (!legal) continue;
                // 이미 고른 기물이 있으면 출발 칸 클릭이 "같은 기물 재클릭 = 취소"가 되므로 먼저 비운다
                mode.Cancel();
                mode.ClickSquare(fx, fy);
                mode.ClickSquare(tx, ty);
                if (promo != PieceType.None) mode.ChoosePromotion(promo);
                Move? pending = mode.PendingMove;
                if (pending.HasValue && pending.Value.FromX == fx && pending.Value.FromY == fy
                    && pending.Value.ToX == tx && pending.Value.ToY == ty && pending.Value.Promotion == promo)
                    Debug.Log("[WizardChess 디버그] 패널에서 " + uci + " 고름 → " + DebugDescribe());
                else
                    Debug.LogWarning("[WizardChess 디버그] 패널에서 " + uci + " 고르기 실패 → " + DebugDescribe());
                return;
            }
            Debug.LogWarning("[WizardChess 디버그] 디버그 수 중 지금 둘 수 있는 수가 없어요 (내 차례인지 확인)");
        }

        static PieceType PromotionFromChar(char c)
        {
            switch (char.ToLower(c))
            {
                case 'q': return PieceType.Queen;
                case 'r': return PieceType.Rook;
                case 'b': return PieceType.Bishop;
                case 'n': return PieceType.Knight;
                default: return PieceType.None;
            }
        }

        /// <summary>디버그 메뉴용: 승진 보기에서 그 기물을 누른 것처럼. 고르는 중이 아니면 false</summary>
        public bool DebugChoosePromotion(PieceType type)
        {
            bool ok = mode.ChoosePromotion(type);
            Debug.Log("[WizardChess 디버그] 패널 승진 " + CommandMode.PieceName(type) + " → " + (ok ? "고름" : "못 고름") + " | " + DebugDescribe());
            return ok;
        }

        /// <summary>디버그 메뉴용: 보드 칸 이름(예: "e2")으로 패널 칸을 누른 것처럼</summary>
        public bool DebugClickSquare(string square)
        {
            if (square == null || square.Length != 2) return false;
            int x = square[0] - 'a', y = square[1] - '1';
            if (x < 0 || x > 7 || y < 0 || y > 7) return false;
            mode.ClickSquare(x, y);
            return true;
        }

        /// <summary>디버그 메뉴용: 확정 버튼과 같은 동작</summary>
        public void DebugConfirm()
        {
            bool ok = mode.Confirm();
            Debug.Log("[WizardChess 디버그] 패널 확정 → " + (ok ? "제출됨" : "제출 안 됨") + " | " + DebugDescribe());
        }

        /// <summary>디버그 메뉴용: 기권 버튼을 한 번 누른 것과 같은 동작 (두 번 눌러야 기권)</summary>
        public void DebugPressResign()
        {
            OnResignClicked();
            Refresh();
            Debug.Log("[WizardChess 디버그] 패널 기권 버튼 → " + DebugDescribe() + " | 버튼=" + resignLabel.text);
        }
    }
}
