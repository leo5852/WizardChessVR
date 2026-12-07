using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>
    /// 3D 보드의 칸 좌표와 월드 위치를 서로 바꾼다. BoardView를 고치지 않고 BoardView가 만든 칸 오브젝트를 읽어서 계산한다.
    /// </summary>
    /// <remarks>
    /// <para>BoardView는 칸을 "Square_a1" 같은 이름의 자식 큐브로 만들고, 칸과 기물 모두에 BoardCell을 붙인다.
    /// 여기서는 a1, h8 칸의 위치로 칸 크기와 방향을 알아낸다.</para>
    /// <para>나중에 BoardView에 같은 기능의 공개 함수가 생기면 이 클래스 안쪽만 그 함수를 부르도록 바꾸면 된다.</para>
    /// </remarks>
    public class BoardGeometry
    {
        readonly BoardView view;
        readonly Transform board;
        readonly Vector3 localA1;      // a1 칸 윗면 중앙 (보드 로컬 좌표)
        readonly float localSquare;    // 칸 한 변 (보드 로컬 단위)

        /// <summary>칸 정보를 읽는 데 성공했는지. BoardView.Start 전이면 false.</summary>
        public bool IsValid { get; }
        /// <summary>읽어 온 BoardView</summary>
        public BoardView View => view;
        /// <summary>칸 한 변의 월드 길이(m)</summary>
        public float SquareSizeWorld => localSquare * board.lossyScale.x;
        /// <summary>칸 한 변 (보드 로컬 단위). BoardView의 squareSize와 같다.</summary>
        public float LocalSquareSize => localSquare;
        /// <summary>보드 Transform</summary>
        public Transform Board => board;

        /// <summary>(x, y) 칸 윗면 중앙의 보드 로컬 위치</summary>
        public Vector3 SquareTopLocal(int x, int y)
        {
            return new Vector3(localA1.x + x * localSquare, localA1.y, localA1.z + y * localSquare);
        }
        /// <summary>보드 윗방향</summary>
        public Vector3 Up => board.up;
        /// <summary>백 진영에서 흑 진영 쪽을 향하는 방향 (보드 +Z)</summary>
        public Vector3 Forward => board.forward;

        public BoardGeometry(BoardView view)
        {
            this.view = view;
            if (view == null) return;
            board = view.transform;

            Transform a1 = null, h8 = null;
            foreach (var cell in view.GetComponentsInChildren<BoardCell>(true))
            {
                if (!IsSquare(cell)) continue;
                if (cell.X == 0 && cell.Y == 0) a1 = cell.transform;
                if (cell.X == 7 && cell.Y == 7) h8 = cell.transform;
            }
            if (a1 == null || h8 == null) return;

            localSquare = (h8.localPosition.x - a1.localPosition.x) / 7f;
            // 칸 큐브는 윗면이 보드 높이에 오도록 반 두께만큼 내려가 있다
            localA1 = a1.localPosition + Vector3.up * (a1.localScale.y * 0.5f);
            IsValid = localSquare > 0f;
        }

        static bool IsSquare(BoardCell cell) => cell.name.StartsWith("Square_");

        /// <summary>(x, y) 칸 윗면 중앙의 월드 위치</summary>
        public Vector3 SquareTopWorld(int x, int y)
        {
            return board.TransformPoint(SquareTopLocal(x, y));
        }

        /// <summary>월드 위치가 보드의 어느 칸 위에 있는지. 보드 밖이면 false.</summary>
        public bool TryWorldToSquare(Vector3 world, out int x, out int y)
        {
            Vector3 local = board.InverseTransformPoint(world);
            float fx = (local.x - localA1.x) / localSquare;
            float fy = (local.z - localA1.z) / localSquare;
            x = Mathf.RoundToInt(fx);
            y = Mathf.RoundToInt(fy);
            return x >= 0 && x < 8 && y >= 0 && y < 8;
        }

        /// <summary>
        /// 칸 중앙에서 얼마나 떨어져 있는지 (칸 한 변 = 1). 보드 면과 평행한 거리만 잰다.
        /// </summary>
        public float OffsetFromCenterInSquares(Vector3 world, int x, int y)
        {
            Vector3 d = world - SquareTopWorld(x, y);
            d = Vector3.ProjectOnPlane(d, Up);
            return d.magnitude / SquareSizeWorld;
        }

        /// <summary>(x, y) 칸에 있는 기물 오브젝트. 없으면 null.</summary>
        /// <remarks>BoardView는 이동 애니메이션이 끝날 때 좌표를 바꾸므로, 연출 시작 시점에는 이동 전 칸으로 찾는다.</remarks>
        public GameObject FindPieceObject(int x, int y)
        {
            if (view == null) return null;
            foreach (var cell in view.GetComponentsInChildren<BoardCell>(true))
            {
                if (cell == null || IsSquare(cell)) continue;
                if (cell.X == x && cell.Y == y) return cell.gameObject;
            }
            return null;
        }

        /// <summary>렌더러를 모두 켜거나 끈다. 내가 탄 기물을 숨길 때 쓴다.</summary>
        public static void SetVisible(GameObject go, bool visible)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        /// <summary>이름으로 자식을 찾는다 (깊이 제한 없음).</summary>
        public static Transform FindDeepChild(Transform root, string name)
        {
            if (root == null) return null;
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                if (t.name == name) return t;
                for (int i = 0; i < t.childCount; i++) stack.Push(t.GetChild(i));
            }
            return null;
        }
    }
}
