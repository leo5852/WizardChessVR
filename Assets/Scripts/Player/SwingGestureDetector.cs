using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>처치 동작 종류. 기물(무기)마다 다르다.</summary>
    public enum SwingKind
    {
        /// <summary>아무 방향으로 빠르게 휘두르기 (비숍 지팡이)</summary>
        Any,
        /// <summary>앞으로 찌르기 (나이트 창)</summary>
        Thrust,
        /// <summary>위에서 아래로 내려치기 (룩 망치)</summary>
        Slam,
        /// <summary>옆으로 베기 (퀸·킹 검)</summary>
        Slash
    }

    /// <summary>
    /// 오른손 컨트롤러의 속도로 휘두르기 동작을 판정한다.
    /// </summary>
    /// <remarks>
    /// <para>속도는 XR Origin 기준 좌표에서 잰다. 그래서 탑승으로 몸이 0.1배가 되어도 실제 공간 속도(m/s)로 판정된다.
    /// 월드 좌표로 재면 축소된 만큼 속도가 1/10로 나와서 판정이 안 된다.</para>
    /// <para>캡처는 실패가 없는 규칙이라 "그 방향으로 빠르게 움직였는가"만 본다.
    /// 더 정교하게 하려면 궤적을 기록해서 템플릿과 비교(DTW, $P 등)하는 방식으로 바꿀 수 있다.</para>
    /// </remarks>
    public class SwingGestureDetector : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;
        [Tooltip("이 속도(실제 m/s)를 넘으면 휘두른 것으로 본다")]
        [SerializeField] float speedThreshold = 1.6f;
        [Tooltip("속도 흔들림을 줄이는 정도 (0~1, 클수록 즉각 반응)")]
        [Range(0.05f, 1f)] [SerializeField] float responsiveness = 0.5f;

        Vector3 previous;
        bool hasPrevious;

        /// <summary>오른손 속도 (XR Origin 기준, 실제 m/s)</summary>
        public Vector3 HandVelocity { get; private set; }
        /// <summary>최근 판정에 쓴 최고 속도 (디버그·튜닝용)</summary>
        public float PeakSpeed { get; private set; }

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
        }

        void Update()
        {
            Transform hand = boarding != null ? boarding.WeaponHand : null;
            Transform root = boarding != null ? boarding.OriginRoot : null;
            if (hand == null || root == null || Time.deltaTime <= 0f)
            {
                hasPrevious = false;
                return;
            }

            // XR Origin 로컬 좌표 = 트래킹 공간 = 실제 m. 시점 이동(블링크)으로 XR Origin이 옮겨져도 값이 튀지 않는다.
            Vector3 p = root.InverseTransformPoint(hand.position);
            if (hasPrevious)
            {
                Vector3 v = (p - previous) / Time.deltaTime;
                HandVelocity = Vector3.Lerp(HandVelocity, v, responsiveness);
            }
            previous = p;
            hasPrevious = true;
        }

        /// <summary>지금 kind 방향으로 휘두르고 있는지</summary>
        public bool IsSwinging(SwingKind kind)
        {
            Vector3 v = HandVelocity;
            float speed;
            switch (kind)
            {
                case SwingKind.Thrust:
                    speed = Vector3.Dot(v, HeadForwardFlat());
                    break;
                case SwingKind.Slam:
                    speed = -v.y;
                    break;
                case SwingKind.Slash:
                    speed = new Vector2(v.x, v.z).magnitude;
                    break;
                default:
                    speed = v.magnitude;
                    break;
            }
            PeakSpeed = Mathf.Max(PeakSpeed, speed);
            return speed > speedThreshold;
        }

        /// <summary>판정 대기를 새로 시작할 때 최고 속도 기록을 지운다.</summary>
        public void ResetPeak() { PeakSpeed = 0f; }

        Vector3 HeadForwardFlat()
        {
            Transform head = boarding.Head;
            Vector3 f = boarding.OriginRoot.InverseTransformDirection(head.forward);
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }

        /// <summary>기물별 처치 동작</summary>
        public static SwingKind KindFor(PieceType type)
        {
            switch (type)
            {
                case PieceType.Knight: return SwingKind.Thrust;
                case PieceType.Rook: return SwingKind.Slam;
                case PieceType.Queen:
                case PieceType.King: return SwingKind.Slash;
                default: return SwingKind.Any;
            }
        }

        /// <summary>안내 문구</summary>
        public static string Describe(SwingKind kind)
        {
            switch (kind)
            {
                case SwingKind.Thrust: return "앞으로 찔러";
                case SwingKind.Slam: return "위에서 내려쳐";
                case SwingKind.Slash: return "옆으로 베어";
                default: return "휘둘러";
            }
        }
    }
}
