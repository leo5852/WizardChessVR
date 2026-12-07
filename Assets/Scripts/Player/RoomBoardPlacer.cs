using Unity.XR.CoreUtils;
using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 룸 스케일 보드: 체스판을 플레이 영역에 맞춰 바닥에 깔고, 블링크 때 보드를 옮긴다.
    /// </summary>
    /// <remarks>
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

        /// <summary>마지막으로 읽은 플레이 영역</summary>
        public PlayArea Area { get; private set; }
        /// <summary>지금 칸 크기 (m)</summary>
        public float SquareSize => Geometry.IsValid ? Geometry.SquareSizeWorld : 0f;
        /// <summary>보드를 한 번이라도 깔았는지</summary>
        public bool IsPlaced { get; private set; }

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

            // 칸 크기 = 짧은 변 ÷ 8 → 보드 오브젝트 배율
            float square = Mathf.Clamp(Area.ShortSide / 8f, minSquareSize, maxSquareSize);
            float k = square / Geometry.LocalSquareSize;
            Vector3 parentScale = board.parent != null ? board.parent.lossyScale : Vector3.one;
            board.localScale = new Vector3(k / parentScale.x, k / parentScale.y, k / parentScale.z);

            // 방향: 영역의 네 방향 중 지금 바라보는 쪽을 "상대 진영 쪽"으로. 보드 +Z는 백 → 흑 방향.
            Vector3 look = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : Area.Forward;
            Vector3 towardOpponent = ClosestAxis(look);
            Vector3 boardForward = playerColor == PieceColor.White ? towardOpponent : -towardOpponent;
            board.rotation = Quaternion.LookRotation(boardForward, Vector3.up);

            Recenter();
            IsPlaced = true;
            Debug.Log("[WizardChess 플레이어] 보드 배치: 영역 " + Area.Width.ToString("0.00") + "×" + Area.Depth.ToString("0.00")
                      + "m (" + (Area.FromDevice ? "기기 경계" : "대체 크기") + "), 칸 " + (square * 100f).ToString("0") + "cm");
            return true;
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

        /// <summary>블링크: (x, y) 칸이 머리 바로 아래 오도록 보드를 수평으로 옮긴다. 회전·높이는 그대로.</summary>
        public void MoveSquareUnder(Vector3 headPosition, int x, int y)
        {
            if (!Geometry.IsValid) return;
            Vector3 delta = headPosition - Geometry.SquareTopWorld(x, y);
            delta.y = 0f;
            Geometry.Board.position += delta;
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
