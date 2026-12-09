using UnityEngine;
using UnityEngine.InputSystem;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>기물별 캡처 동작 (기획 #5 "기물별 캡처 동작")</summary>
    public enum CaptureGesture
    {
        /// <summary>킹 셉터: 아래에서 머리 위로 높이 들어 올린다</summary>
        Raise,
        /// <summary>퀸 장검: 옆으로 크게 벤다 (오른쪽 → 왼쪽)</summary>
        SlashLeft,
        /// <summary>비숍 지팡이: 대각선으로 휘두른다 (오른쪽 위 → 왼쪽 아래)</summary>
        DiagonalDownLeft,
        /// <summary>나이트 창: 앞으로 곧게 찌른다</summary>
        Thrust,
        /// <summary>룩 활: 오른손으로 겨누고 왼손 그립으로 시위를 당겼다 놓는다</summary>
        BowDraw,
    }

    /// <summary>한 프레임의 판정 결과</summary>
    public enum GestureState { None, Weak, Success }

    /// <summary>
    /// 캡처 동작 판정. 방향이 대략 맞고 너무 약하지만 않으면 성공(기획 #5 "판정의 기획 의도").
    /// </summary>
    /// <remarks>
    /// <para>속도는 XR Origin 기준(트래킹 공간 = 실제 m/s)으로 재고, 방향은 플레이어가 지금 보는 방향 기준이다.</para>
    /// <para>약하게 휘두르면 Weak(기물이 살짝 흔들리고 약한 진동). 다시 휘두르면 된다.</para>
    /// <para>룩: 왼손 그립을 누른 채 왼손을 오른손에서 충분히(기본 30cm) 떨어뜨렸다가 놓으면 성공. 조준은 보지 않는다.</para>
    /// <para>개발용: F4 = 바로 성공, F6을 누르고 있다가 떼면 룩 시위(에디터·시뮬레이터 테스트용).</para>
    /// </remarks>
    public class SwingGestureDetector : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;

        [Header("휘두르기")]
        [Tooltip("그 방향 속도가 이 값(실제 m/s) 이상이면 성공")]
        [SerializeField] float successSpeed = 1.5f;
        [Tooltip("그 방향 속도가 이 값 이상이면 '약하게 휘두름'")]
        [SerializeField] float weakSpeed = 0.7f;
        [Tooltip("손이 움직인 방향과 정해진 방향 사이 허용 각도 (도)")]
        [SerializeField] float directionTolerance = 50f;
        [Tooltip("킹: 손이 머리 높이에서 이만큼(m) 아래까지 올라와야 '머리 위로 들어 올림'")]
        [SerializeField] float raiseHeadMargin = 0.15f;
        [Range(0.05f, 1f)] [SerializeField] float responsiveness = 0.5f;

        [Header("룩 활")]
        [Tooltip("시위를 이만큼(m, 오른손에서 왼손까지) 당기면 '충분히 당김'")]
        [SerializeField] float bowDrawDistance = 0.3f;

        InputAction leftGrip, debugSuccess, debugBow;
        Vector3 previous;
        bool hasPrevious;
        float lastWeakTime = -10f;
        Transform leftHand;

        bool drawing;
        float drawMax;
        float debugDrawStart;

        /// <summary>오른손 속도 (XR Origin 기준, 실제 m/s)</summary>
        public Vector3 HandVelocity { get; private set; }
        /// <summary>판정에 쓴 최고 속도 (튜닝용 로그)</summary>
        public float PeakSpeed { get; private set; }
        /// <summary>룩: 시위를 당기는 중인지, 얼마나 당겼는지 (0~1)</summary>
        public bool IsDrawing => drawing;
        public float DrawRatio { get; private set; }
        public Transform LeftHand => leftHand;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            leftGrip = new InputAction("BowGrip", InputActionType.Button);
            leftGrip.AddBinding("<XRController>{LeftHand}/{GripButton}");
            debugSuccess = new InputAction("DebugCaptureSuccess", InputActionType.Button, "<Keyboard>/f4");
            debugBow = new InputAction("DebugBowDraw", InputActionType.Button, "<Keyboard>/f6");
        }

        void OnEnable() { leftGrip.Enable(); debugSuccess.Enable(); debugBow.Enable(); }
        void OnDisable() { leftGrip.Disable(); debugSuccess.Disable(); debugBow.Disable(); }
        void OnDestroy() { leftGrip.Dispose(); debugSuccess.Dispose(); debugBow.Dispose(); }

        void Update()
        {
            Transform hand = boarding != null ? boarding.WeaponHand : null;
            Transform root = boarding != null ? boarding.OriginRoot : null;
            if (leftHand == null && root != null) leftHand = BoardGeometry.FindDeepChild(root, "Left Controller");
            if (hand == null || root == null || Time.deltaTime <= 0f)
            {
                hasPrevious = false;
                return;
            }
            // XR Origin 로컬 = 트래킹 공간 = 실제 m. 블링크로 보드가 옮겨져도 값이 튀지 않는다.
            Vector3 p = root.InverseTransformPoint(hand.position);
            if (hasPrevious) HandVelocity = Vector3.Lerp(HandVelocity, (p - previous) / Time.deltaTime, responsiveness);
            previous = p;
            hasPrevious = true;
        }

        /// <summary>판정을 새로 시작한다 (캡처 동작 시작 때).</summary>
        public void ResetState()
        {
            PeakSpeed = 0f;
            drawing = false;
            drawMax = 0f;
            DrawRatio = 0f;
            lastWeakTime = -10f;
        }

        /// <summary>이번 프레임의 판정. 매 프레임 부른다.</summary>
        public GestureState Evaluate(CaptureGesture gesture)
        {
            if (Debug.isDebugBuild && debugSuccess.WasPressedThisFrame()) return GestureState.Success;
            return gesture == CaptureGesture.BowDraw ? EvaluateBow() : EvaluateSwing(gesture);
        }

        GestureState EvaluateSwing(CaptureGesture gesture)
        {
            Transform root = boarding.OriginRoot, head = boarding.Head;
            if (root == null || head == null) return GestureState.None;

            Vector3 f = Flat(root.InverseTransformDirection(head.forward));
            Vector3 r = Vector3.Cross(Vector3.up, f);   // 플레이어 오른쪽
            Vector3 dir;
            switch (gesture)
            {
                case CaptureGesture.Raise: dir = Vector3.up; break;
                case CaptureGesture.SlashLeft: dir = -r; break;
                case CaptureGesture.DiagonalDownLeft: dir = (-r + Vector3.down).normalized; break;
                default: dir = f; break;
            }

            Vector3 v = HandVelocity;
            float along = Vector3.Dot(v, dir);
            PeakSpeed = Mathf.Max(PeakSpeed, along);
            if (along < weakSpeed) return GestureState.None;

            float angle = Vector3.Angle(v, dir);
            bool directionOk = angle <= directionTolerance;
            if (gesture == CaptureGesture.Raise)
            {
                // 머리 위로 "높이" 들어 올렸는지: 오른손 높이가 머리 근처까지 올라왔는지
                float handY = root.InverseTransformPoint(boarding.WeaponHand.position).y;
                float headY = root.InverseTransformPoint(head.position).y;
                directionOk &= handY >= headY - raiseHeadMargin;
            }

            if (along >= successSpeed && directionOk) return GestureState.Success;
            return WeakOnce(angle <= directionTolerance + 20f);
        }

        GestureState EvaluateBow()
        {
            Transform root = boarding.OriginRoot;
            bool gripHeld = leftGrip.IsPressed() || (Debug.isDebugBuild && debugBow.IsPressed());
            bool keyboard = Debug.isDebugBuild && debugBow.IsPressed() && !leftGrip.IsPressed();

            if (gripHeld)
            {
                if (!drawing)
                {
                    drawing = true;
                    drawMax = 0f;
                    debugDrawStart = Time.time;
                }
                float dist;
                if (keyboard) dist = Mathf.Clamp01((Time.time - debugDrawStart) / 0.6f) * bowDrawDistance;   // 키보드: 누르고 있는 시간
                else if (leftHand != null && root != null && boarding.WeaponHand != null)
                    dist = Vector3.Distance(root.InverseTransformPoint(leftHand.position), root.InverseTransformPoint(boarding.WeaponHand.position));
                else dist = 0f;

                DrawRatio = Mathf.Clamp01(dist / bowDrawDistance);
                drawMax = Mathf.Max(drawMax, DrawRatio);
                PeakSpeed = Mathf.Max(PeakSpeed, dist);
                return GestureState.None;
            }

            if (!drawing) return GestureState.None;
            // 시위를 놓음
            drawing = false;
            float pulled = drawMax;
            DrawRatio = 0f;
            if (pulled >= 1f) return GestureState.Success;
            return pulled >= 0.3f ? WeakOnce(true) : GestureState.None;
        }

        GestureState WeakOnce(bool condition)
        {
            if (!condition || Time.time - lastWeakTime < 0.6f) return GestureState.None;
            lastWeakTime = Time.time;
            return GestureState.Weak;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
        }

        // ───────────────────────── 기물별 정보 ─────────────────────────

        public static CaptureGesture GestureFor(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return CaptureGesture.Raise;
                case PieceType.Queen: return CaptureGesture.SlashLeft;
                case PieceType.Rook: return CaptureGesture.BowDraw;
                case PieceType.Bishop: return CaptureGesture.DiagonalDownLeft;
                default: return CaptureGesture.Thrust;
            }
        }

        /// <summary>안내 바에 띄울 한 줄</summary>
        public static string Describe(CaptureGesture g)
        {
            switch (g)
            {
                case CaptureGesture.Raise: return "셉터를 아래에서 머리 위로 높이 들어 올리세요";
                case CaptureGesture.SlashLeft: return "장검을 오른쪽에서 왼쪽으로 크게 베세요";
                case CaptureGesture.BowDraw: return "왼손 그립으로 시위를 당겼다 놓으세요";
                case CaptureGesture.DiagonalDownLeft: return "지팡이를 오른쪽 위에서 왼쪽 아래로 휘두르세요";
                default: return "창을 앞으로 곧게 찌르세요";
            }
        }
    }
}
