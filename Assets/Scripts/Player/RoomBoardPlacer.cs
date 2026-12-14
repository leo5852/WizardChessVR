using Unity.XR.CoreUtils;
using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 보드 배치: 체스판을 방 바닥에 깔고, 블링크·순간이동 때 보드를 옮긴다.
    /// </summary>
    /// <remarks>
    /// <para><b>12-10 기획 변경 (기본)</b>: 보드를 방에 맞춰 줄이면 너무 작아서, 기물을 사람 키만큼(킹 높이 <see cref="kingHeight"/>) 크게
    /// 고정한다. 칸은 약 1m, 판은 약 8.5m라 방보다 크므로 걷기와 함께 칸 순간이동(PlayerBoarding.TryTeleportTo)으로 다닌다.
    /// "보드 맞추기"는 쓰지 않는다. 시작할 때는 내 진영 첫 줄 뒤에 서서 판 전체를 보며 탈 기물을 고른다.</para>
    /// <para>아래는 <see cref="fitToRoom"/>을 켰을 때의 예전 방식이다.</para>
    /// <para><b>기획 #3</b>: 보드 전체가 플레이 영역 안에 들어가도록 놓고 칸 크기는 짧은 변 ÷ 8.
    /// 플레이어는 실제 키 그대로이고 걸음과 보드 위 이동은 1:1. 걷는 동안 보드는 방에 고정된다.</para>
    /// <para><b>기획 #3·#5</b>: 블링크로 다른 칸에 옮겨질 때는 플레이어가 아니라 보드가 옮겨져 새 칸이 발밑에 온다.
    /// 바라보는 방향은 바꾸지 않는다(보드도 회전하지 않음).</para>
    /// <para>BoardView는 수정하지 않는다. BoardView가 만든 보드 오브젝트(ChessBoard)의 위치·회전·크기만 바꾼다.
    /// 칸 크기는 보드 오브젝트를 균일하게 키워서 맞추므로 기물도 같은 비율로 커진다.
    /// 기물 크기는 BoardView의 King Height In Squares(칸 대비 킹 높이)로 조절한다.</para>
    /// </remarks>
    public class RoomBoardPlacer : MonoBehaviour
    {
        [SerializeField] BoardView boardView;
        [SerializeField] XROrigin xrOrigin;

        [Header("보드 크기 (12-10 기획 변경)")]
        [Tooltip("켜면 예전 방식: 보드를 플레이 영역에 맞춰 줄인다(칸 = 짧은 변 ÷ 8, 보드 맞추기 사용). 끄면 킹 높이로 정한 고정 크기")]
        [SerializeField] bool fitToRoom = false;
        [Tooltip("킹 높이 (m). 다른 기물과 칸 크기는 지금 모델 비율대로 따라간다. 1.7이면 칸 약 1.06m, 판 약 8.5m")]
        [SerializeField] float kingHeight = 1.7f;
        [Tooltip("킹을 못 찾을 때 쓸 '칸 대비 킹 높이' (지금 모델은 약 1.6)")]
        [SerializeField] float fallbackKingPerSquare = 1.6f;
        [Tooltip("대국을 시작할 때 내 진영 첫 줄에서 몇 칸 뒤에 서는지")]
        [SerializeField] float startBehindRanks = 1.2f;

        [Header("플레이 영역")]
        [Tooltip("기기 경계를 못 읽을 때(에디터·시뮬레이터) 쓸 플레이 영역 크기 (가로, 세로 m)")]
        [SerializeField] Vector2 fallbackPlayArea = new Vector2(2f, 2f);
        [Tooltip("칸 크기 하한·상한 (m). 영역이 아주 작거나 클 때 보호용")]
        [SerializeField] float minSquareSize = 0.15f;
        [SerializeField] float maxSquareSize = 0.5f;
        [Tooltip("칸 중앙이 영역 가장자리에서 이만큼(m) 안쪽이어야 '영역 안'으로 본다")]
        [SerializeField] float insideMargin = 0.05f;
        [Tooltip("바닥과 칸 윗면이 겹쳐 깜빡이지 않도록 띄우는 높이 (m)")]
        [SerializeField] float floorLift = 0.003f;

        [Header("보드 맞추기 표시")]
        [SerializeField] Color centerMarkerColor = new Color(1f, 0.82f, 0.2f, 0.8f);

        BoardGeometry geometry;
        GameObject centerMarker;
        GameFlow flow;

        /// <summary>마지막으로 읽은 플레이 영역</summary>
        public PlayArea Area { get; private set; }
        /// <summary>지금 칸 크기 (m)</summary>
        public float SquareSize => Geometry.IsValid ? Geometry.SquareSizeWorld : 0f;
        /// <summary>
        /// 대국을 시작할 때 머리가 판 가장자리(내 진영 첫 줄 뒤)에서 떨어져 서는 거리 (m). 홀이 이만큼 더 비워 둔다.
        /// 예전 방식(fitToRoom, 판을 영역 가운데에)이면 0.
        /// </summary>
        public float StartBehindDistance => fitToRoom ? 0f : startBehindRanks * SquareSize;

        /// <summary>
        /// 블링크로 자리를 옮길 때 판 대신 플레이어(XR Origin)를 옮기는지. 큰 판(고정 크기)이면 true:
        /// 판은 홀 안 제자리에 두고 플레이어가 움직인다 (스틱 이동을 넣으며 12-14에 바꿈. 판이 홀 벽 쪽으로 밀려나지 않게).
        /// 예전 방식(fitToRoom)은 판을 옮긴다.
        /// </summary>
        public bool MovesPlayer => !fitToRoom;

        /// <summary>플레이어(XR Origin)가 수평으로 옮겨짐. 인자는 옮긴 거리. 공중에 놓인 화면(지휘 패널, 안내 바 등)이 같이 따라온다</summary>
        public static event System.Action<Vector3> PlayerShifted;

        /// <summary>플레이어(XR Origin)를 수평으로 옮긴다 (블링크, 스틱 이동). 머리와 손이 같이 움직인다</summary>
        public void MovePlayerBy(Vector3 delta)
        {
            delta.y = 0f;
            if (xrOrigin == null || delta.sqrMagnitude < 1e-10f) return;
            xrOrigin.transform.position += delta;
            PlayerShifted?.Invoke(delta);
        }
        /// <summary>보드를 한 번이라도 깔았는지</summary>
        public bool IsPlaced { get; private set; }
        /// <summary>PlaceInRoom을 부른 횟수. 배너처럼 판 방향을 따라야 하는 것이 "다시 깔렸는지" 알아챌 때 쓴다</summary>
        public int PlaceCount { get; private set; }
        /// <summary>마지막으로 깔 때 플레이어에게서 상대 진영 쪽을 향하는 수평 방향 (시작할 때 바라보던 쪽)</summary>
        public Vector3 TowardOpponent { get; private set; } = Vector3.forward;
        /// <summary>예전 방식(방에 맞춰 줄이기 + 보드 맞추기)인지</summary>
        public bool FitToRoom => fitToRoom;

        public BoardGeometry Geometry
        {
            get
            {
                if (geometry == null || !geometry.IsValid) geometry = new BoardGeometry(boardView);
                return geometry;
            }
        }

        void Awake()
        {
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            if (xrOrigin == null) xrOrigin = FindAnyObjectByType<XROrigin>();
            flow = FindAnyObjectByType<GameFlow>();
        }

        // ───────────────────────── 배치 ─────────────────────────

        /// <summary>
        /// 플레이 영역을 다시 읽고 보드를 영역 가운데 바닥에 깐다. 대국을 시작할 때 부른다.
        /// </summary>
        /// <param name="playerColor">플레이어 진영. 내 진영이 내 쪽(지금 바라보는 방향의 반대편)에 오게 돌린다.</param>
        /// <param name="head">플레이어 머리. 바라보는 방향으로 보드 방향을 정한다.</param>
        public bool PlaceInRoom(PieceColor playerColor, Transform head)
        {
            if (xrOrigin == null || !Geometry.IsValid) return false;

            Area = PlayArea.Read(xrOrigin, fallbackPlayArea);
            Transform board = Geometry.Board;

            // 칸 크기: 고정(킹 높이 기준) 또는 예전 방식(짧은 변 ÷ 8) → 보드 오브젝트 배율
            float square = fitToRoom ? Mathf.Clamp(Area.ShortSide / 8f, minSquareSize, maxSquareSize) : SquareForKingHeight();
            float k = square / Geometry.LocalSquareSize;
            Vector3 parentScale = board.parent != null ? board.parent.lossyScale : Vector3.one;
            board.localScale = new Vector3(k / parentScale.x, k / parentScale.y, k / parentScale.z);

            // 방향: 영역의 네 방향 중 지금 바라보는 쪽을 "상대 진영 쪽"으로. 보드 +Z는 백 → 흑 방향.
            Vector3 look = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : Area.Forward;
            Vector3 towardOpponent = ClosestAxis(look);
            Vector3 boardForward = playerColor == PieceColor.White ? towardOpponent : -towardOpponent;
            board.rotation = Quaternion.LookRotation(boardForward, Vector3.up);
            TowardOpponent = towardOpponent.normalized;

            if (fitToRoom) Recenter();
            else StandBehindOwnRank(playerColor, towardOpponent, square, head);
            IsPlaced = true;
            PlaceCount++;
            Debug.Log("[WizardChess 플레이어] 보드 배치: " + (fitToRoom ? "방에 맞춤" : "고정 크기 (킹 " + kingHeight.ToString("0.0#") + "m)")
                      + ", 영역 " + Area.Width.ToString("0.00") + "×" + Area.Depth.ToString("0.00")
                      + "m (" + (Area.FromDevice ? "기기 경계" : "대체 크기") + "), 칸 " + (square * 100f).ToString("0") + "cm");
            return true;
        }

        /// <summary>킹 높이가 kingHeight(m)가 되는 칸 크기. 지금 판에 놓인 킹의 높이를 재서 모델 비율을 구한다.</summary>
        float SquareForKingHeight()
        {
            float perSquare = fallbackKingPerSquare;
            float squareNow = Geometry.SquareSizeWorld;
            for (int x = 0; x < 8 && squareNow > 0f; x++)
                for (int y = 0; y < 8; y++)
                {
                    if (flow == null || flow.GetPiece(x, y).Type != PieceType.King) continue;
                    GameObject king = Geometry.FindPieceObject(x, y);
                    if (king == null) continue;
                    var rs = king.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0) continue;
                    Bounds b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    if (b.size.y > 0.001f) perSquare = b.size.y / squareNow;
                    x = 8;
                    break;
                }
            return kingHeight / Mathf.Max(0.1f, perSquare);
        }

        /// <summary>시작 위치: 내 진영 첫 줄 가운데에서 startBehindRanks칸 뒤가 머리 아래 오게, 칸 윗면은 바닥 높이에.</summary>
        void StandBehindOwnRank(PieceColor playerColor, Vector3 towardOpponent, float square, Transform head)
        {
            Transform board = Geometry.Board;
            int rank = playerColor == PieceColor.White ? 0 : 7;
            Vector3 backRankMid = (Geometry.SquareTopWorld(3, rank) + Geometry.SquareTopWorld(4, rank)) * 0.5f;
            Vector3 spot = backRankMid - towardOpponent.normalized * (0.5f + startBehindRanks) * square;
            Vector3 stand = head != null ? head.position : Area.Center;
            Vector3 delta = stand - spot;
            delta.y = Area.Center.y + floorLift - backRankMid.y;
            board.position += delta;
        }

        /// <summary>보드 맞추기: 방향·크기는 그대로 두고 보드 중앙을 영역 중앙 바닥에 맞춘다.</summary>
        public void Recenter()
        {
            if (!Geometry.IsValid) return;
            Transform board = Geometry.Board;
            // 보드 로컬 원점이 판 중앙(BoardView.SquareCenter 기준)이고, 칸 윗면 높이는 로컬 y = a1 윗면
            Vector3 centerTop = board.TransformPoint(new Vector3(0f, Geometry.SquareTopLocal(0, 0).y, 0f));
            Vector3 target = Area.Center + Vector3.up * floorLift;
            board.position += target - centerTop;
        }

        /// <summary>블링크: (x, y) 칸이 머리 바로 아래 오게 한다. 큰 판이면 플레이어를, 예전 방식이면 보드를 수평으로 옮긴다. 회전·높이는 그대로.</summary>
        public void MoveSquareUnder(Vector3 headPosition, int x, int y)
        {
            if (!Geometry.IsValid) return;
            Vector3 delta = headPosition - Geometry.SquareTopWorld(x, y);
            delta.y = 0f;
            // 큰 판: 판은 그대로 두고 플레이어를 그 칸 위로 옮긴다 (보이는 결과는 같다)
            if (MovesPlayer) MovePlayerBy(-delta);
            else Geometry.Board.position += delta;
        }

        /// <summary>(x, y) 칸 중앙이 플레이 영역 안에 있는지</summary>
        public bool IsSquareInside(int x, int y)
        {
            return Area.Contains(Geometry.SquareTopWorld(x, y), insideMargin);
        }

        // ───────────────────────── 보드 맞추기 표시 ─────────────────────────

        /// <summary>방 가운데 바닥의 "보드 맞추기" 표시를 켜거나 끈다.</summary>
        public void ShowCenterMarker(bool show)
        {
            if (show && centerMarker == null)
            {
                centerMarker = new GameObject("RefitCenterMarker");
                var mf = centerMarker.AddComponent<MeshFilter>();
                mf.sharedMesh = MarkerMeshes.Ring(0.36f, 0.5f);
                var mr = centerMarker.AddComponent<MeshRenderer>();
                mr.sharedMaterial = MarkerMeshes.CreateMaterial(centerMarkerColor, 3000);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (centerMarker == null) return;
            centerMarker.SetActive(show);
            if (show)
            {
                centerMarker.transform.position = Area.Center + Vector3.up * 0.012f;
                centerMarker.transform.localScale = Vector3.one * 0.6f;   // 지름 약 60cm
            }
        }

        Vector3 ClosestAxis(Vector3 dir)
        {
            Vector3[] axes = { Area.Forward, -Area.Forward, Area.Right, -Area.Right };
            Vector3 best = axes[0];
            float bestDot = float.MinValue;
            foreach (var a in axes)
            {
                float d = Vector3.Dot(dir.normalized, a);
                if (d > bestDot) { bestDot = d; best = a; }
            }
            return best;
        }
    }
}
