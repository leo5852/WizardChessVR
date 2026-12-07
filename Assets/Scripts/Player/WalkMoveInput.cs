using UnityEngine;
using UnityEngine.InputSystem;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 걷기 이동: 탑승한 상태에서 실제로 걸어서 다른 칸 위에 서면, 그 칸이 갈 수 있는 칸일 때 표시하고 A로 확정한다.
    /// </summary>
    /// <remarks>
    /// <para>걷기만으로 바로 두면 실수로 수가 나가기 쉬워서 버튼 확정을 넣었다.</para>
    /// <para>먼 칸(퀸·룩·비숍의 긴 이동)은 걸어갈 수 없으므로 레이저로 초록 칸을 누르면 된다.
    /// PlayerBoarding이 내 차례마다 탄 기물을 선택해 두기 때문에 BoardInputAdapter가 그대로 처리한다.</para>
    /// <para>실제로 걷는 이동은 눈과 몸의 움직임이 일치해서 멀미가 거의 없다. 그래서 비네팅은 넣지 않았다.</para>
    /// </remarks>
    public class WalkMoveInput : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;
        [SerializeField] Color markerColor = new Color(1f, 0.85f, 0.2f);
        [Tooltip("방 중앙(트래킹 원점)에서 이만큼(실제 m) 멀어지면 레이저 이동을 권한다")]
        [SerializeField] float roomEdgeWarning = 1.0f;

        InputAction confirm;
        GameObject marker;
        int targetX = -1, targetY = -1;
        Move targetMove;
        string steadyHint;   // 이 스크립트가 띄운 계속 보이는 안내 (지울 때 다른 안내를 지우지 않으려고 기억)

        /// <summary>지금 A를 누르면 걷기 이동이 확정되는 상태인지. BoardingInput이 A 버튼을 양보할 때 본다.</summary>
        public bool HasTarget { get; private set; }

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            confirm = PlayerButtons.CreateA("WalkConfirm");
        }

        void OnEnable() { confirm.Enable(); }

        void OnDisable()
        {
            confirm.Disable();
            ClearTarget();
        }

        void OnDestroy()
        {
            confirm.Dispose();
            if (marker != null) Destroy(marker);
        }

        void Update()
        {
            if (boarding == null || !boarding.IsBoarded || boarding.IsTransitioning
                || boarding.Flow == null || !boarding.Flow.IsPlayerTurn || !boarding.Geometry.IsValid)
            {
                ClearTarget();
                return;
            }

            BoardGeometry geo = boarding.Geometry;
            Vector3 head = boarding.Head.position;

            // 머리가 지금 어느 칸 위에 있는지. 칸이 바뀔 때만 합법수를 다시 확인한다.
            int x, y;
            bool onOtherSquare = geo.TryWorldToSquare(head, out x, out y)
                                 && !(x == boarding.BoardedX && y == boarding.BoardedY);
            if (!onOtherSquare) { x = -1; y = -1; }
            if (x != targetX || y != targetY)
            {
                targetX = x;
                targetY = y;
                HasTarget = onOtherSquare && FindLegalMove(x, y, out targetMove);
            }

            if (HasTarget)
            {
                ShowMarker(geo, x, y);
                SetSteadyHint("A: " + Board.SquareName(x, y) + " 칸으로 이동");
                if (confirm.WasPressedThisFrame()) Submit();
                return;
            }

            HideMarker();

            // 방 가장자리 경고: 트래킹 원점(가디언 중앙 근처)에서의 실제 거리
            Vector3 local = boarding.OriginRoot.InverseTransformPoint(head);
            float fromCenter = new Vector2(local.x, local.z).magnitude;
            SetSteadyHint(fromCenter > roomEdgeWarning ? "방 가장자리예요. 먼 칸은 레이저로 고르세요" : null);
        }

        bool FindLegalMove(int x, int y, out Move move)
        {
            foreach (Move m in boarding.Flow.GetLegalMovesFrom(boarding.BoardedX, boarding.BoardedY))
            {
                // 승진은 퀸 자동 (BoardInputAdapter와 같은 규칙). 탈 수 있는 기물은 폰이 아니라 실제로는 해당 없음.
                if (m.ToX == x && m.ToY == y && (m.Promotion == PieceType.None || m.Promotion == PieceType.Queen))
                {
                    move = m;
                    return true;
                }
            }
            move = default;
            return false;
        }

        void Submit()
        {
            Move m = targetMove;
            ClearTarget();
            if (boarding.Flow.TrySubmitPlayerMove(m)) PlayerHaptics.Pulse(true, 0.4f, 0.08f);
        }

        void ClearTarget()
        {
            HasTarget = false;
            targetX = targetY = -1;
            HideMarker();
            SetSteadyHint(null);
        }

        void SetSteadyHint(string message)
        {
            if (message == steadyHint) return;
            PlayerHint hint = boarding != null ? boarding.Hint : null;
            steadyHint = message;
            if (hint == null) return;
            if (message == null) hint.Hide();
            else hint.ShowSteady(message);
        }

        void ShowMarker(BoardGeometry geo, int x, int y)
        {
            if (marker == null)
            {
                marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = "WalkTargetMarker";
                Destroy(marker.GetComponent<Collider>());   // 레이저와 칸 클릭을 가리지 않게
                var r = marker.GetComponent<Renderer>();
                var mat = Resources.Load<Material>("WizardChess/BoardPrimitive");
                if (mat != null) r.sharedMaterial = mat;
                r.material.color = markerColor;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            float sq = geo.SquareSizeWorld;
            marker.transform.SetPositionAndRotation(
                geo.SquareTopWorld(x, y) + geo.Up * (sq * 0.02f),
                Quaternion.FromToRotation(Vector3.up, geo.Up));
            marker.transform.localScale = new Vector3(sq * 0.8f, sq * 0.01f, sq * 0.8f);
            marker.SetActive(true);
        }

        void HideMarker()
        {
            if (marker != null) marker.SetActive(false);
        }
    }
}
