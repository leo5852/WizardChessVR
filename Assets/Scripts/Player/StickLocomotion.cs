using UnityEngine;
using UnityEngine.InputSystem;

namespace WizardChess.Player
{
    /// <summary>
    /// 왼손 스틱으로 판 위를 걸어 다니기 (12-14 사용자 요청). 실제로 걷기, 칸을 눌러 순간이동에 더한 세 번째 이동 방법.
    /// </summary>
    /// <remarks>
    /// <para>기획 #6·#10은 원래 "스틱 이동 없음"이었다 (멀미 때문에). 보드가 사람 키만큼 커져(판 8.5m) 방 안에서 다 걸을 수 없어 추가했다.
    /// 멀미를 줄이려고 머리가 보는 방향으로만, 사람 걷는 빠르기 정도로, 부드럽게 가속·감속한다. 회전은 여전히 몸으로.</para>
    /// <para>플레이어(XR Origin)를 옮긴다(판은 홀 안 제자리). 판 밖으로는 나가지 못하게 막고, 실제로 걸어서 판 밖에 있으면 판 쪽으로 돌아오는 방향만 받는다
    /// (판 밖으로 나가면 기권을 묻기 때문, 기획 #1).</para>
    /// <para>탑승한 뒤에만, 일시정지·메뉴 화면·잡기 동작·블링크·탈 기물 고르기 중에는 움직이지 않는다. 상대 턴에도 걸을 수 있다(실제 걷기와 같다).</para>
    /// <para>PlayerBoarding이 자기 오브젝트에 붙인다. 에디터는 게임패드 왼쪽 스틱으로도 된다.</para>
    /// </remarks>
    public class StickLocomotion : MonoBehaviour
    {
        [Tooltip("최고 빠르기 (m/s). 사람 걷는 빠르기 정도")]
        [SerializeField] float speed = 1.6f;
        [Tooltip("빨라지고 느려지는 정도 (m/s²). 갑자기 출발·정지하지 않게")]
        [SerializeField] float acceleration = 6f;
        [Tooltip("이보다 작게 기울이면 무시한다 (스틱 흔들림)")]
        [SerializeField, Range(0f, 0.5f)] float deadZone = 0.15f;
        [Tooltip("판 가장자리 칸 중심에서 바깥으로 갈 수 있는 거리 (칸 한 변 대비). 0.4면 판 테두리 바로 안쪽까지")]
        [SerializeField] float edgeInSquares = 0.4f;

        PlayerBoarding boarding;
        InputAction move;
        Vector3 velocity;

        /// <summary>스틱으로 움직이는 중인지</summary>
        public bool IsMoving => velocity.sqrMagnitude > 1e-4f;

        void Awake()
        {
            boarding = GetComponent<PlayerBoarding>();
            move = new InputAction("StickMove", InputActionType.Value, expectedControlType: "Vector2");
            move.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
            move.AddBinding("<Gamepad>/leftStick");
        }

        void OnEnable() => move.Enable();
        void OnDisable() { move.Disable(); velocity = Vector3.zero; }
        void OnDestroy() => move.Dispose();

        bool CanMove
        {
            get
            {
                if (boarding == null || GamePause.IsPaused || WizardChess.Lobby.LobbyMenu.IsShowing) return false;
                if (!boarding.IsBoarded || boarding.IsSelecting || boarding.IsTransitioning || CaptureCinematic.IsPlaying) return false;
                if (boarding.Flow == null || !boarding.Flow.IsGameStarted || boarding.Flow.IsGameOver) return false;
                return boarding.Head != null && boarding.Placer != null && boarding.Placer.MovesPlayer && boarding.Geometry.IsValid;
            }
        }

        void Update()
        {
            if (!CanMove) { velocity = Vector3.zero; return; }
            Transform head = boarding.Head;

            Vector2 stick = move.ReadValue<Vector2>();
            if (stick.magnitude < deadZone) stick = Vector2.zero;
            else stick = stick.normalized * Mathf.InverseLerp(deadZone, 1f, Mathf.Min(1f, stick.magnitude));   // 데드존 밖에서 0부터 부드럽게

            // 머리가 보는 방향 기준 (위아래로 본 것은 빼고 수평으로만)
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 desired = (fwd * stick.y + right * stick.x) * speed;
            velocity = Vector3.MoveTowards(velocity, desired, acceleration * Time.deltaTime);
            if (velocity.sqrMagnitude < 1e-6f) return;

            Vector3 from = head.position;
            Vector3 to = from + velocity * Time.deltaTime;
            Vector3 allowed = KeepOnBoard(from, to);
            Vector3 delta = allowed - from;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-10f) { velocity = Vector3.zero; return; }   // 판 끝에 막힘
            boarding.Placer.MovePlayerBy(delta);
        }

        /// <summary>
        /// 판 안이면 판 테두리 안쪽으로 자른다. 이미 판 밖이면(실제로 걸어 나감) 판에 가까워지는 움직임만 받는다.
        /// </summary>
        Vector3 KeepOnBoard(Vector3 from, Vector3 to)
        {
            BoardGeometry geo = boarding.Geometry;
            Transform board = geo.Board;
            Vector3 a = geo.SquareTopLocal(0, 0), b = geo.SquareTopLocal(7, 7);
            float edge = geo.LocalSquareSize * edgeInSquares;
            float minX = Mathf.Min(a.x, b.x) - edge, maxX = Mathf.Max(a.x, b.x) + edge;
            float minZ = Mathf.Min(a.z, b.z) - edge, maxZ = Mathf.Max(a.z, b.z) + edge;

            Vector3 lf = board.InverseTransformPoint(from), lt = board.InverseTransformPoint(to);
            bool fromInside = lf.x >= minX && lf.x <= maxX && lf.z >= minZ && lf.z <= maxZ;
            if (fromInside)
            {
                // 축마다 잘라서 테두리를 따라 미끄러지게
                lt.x = Mathf.Clamp(lt.x, minX, maxX);
                lt.z = Mathf.Clamp(lt.z, minZ, maxZ);
                return board.TransformPoint(lt);
            }
            float Outside(Vector3 l) => new Vector2(Mathf.Max(0f, minX - l.x, l.x - maxX), Mathf.Max(0f, minZ - l.z, l.z - maxZ)).magnitude;
            return Outside(lt) <= Outside(lf) ? to : from;
        }
    }
}
