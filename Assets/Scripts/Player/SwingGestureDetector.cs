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
        /// <summary>비숍 지팡이: 정면을 향해 지팡이 끝으로 원을 크게 그린다 → 빛 구체가 적 주위를 돌다 타격 (사용자 결정 12-10, 기획 #5의 대각선 휘두르기 대신)</summary>
        Circle,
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
    /// <para>비숍: 지팡이 끝이 플레이어 정면을 향한 면에서 원을 한 바퀴 가까이(기본 300°) 크게(반지름 15cm 이상) 돌면 성공. 방향(시계·반시계)은 보지 않는다.</para>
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

        [Header("비숍 원 그리기")]
        [Tooltip("지팡이 끝이 그린 원의 평균 반지름이 이 값(실제 m) 이상이어야 '크게'")]
        [SerializeField] float circleMinRadius = 0.15f;
        [Tooltip("원 둘레를 이만큼(도) 돌면 성공 (한 바퀴 = 360)")]
        [SerializeField] float circleSweep = 300f;
        [Tooltip("이 시간(초) 안에 그린 궤적만 본다")]
        [SerializeField] float circleWindow = 2.5f;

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

        // 비숍 원: 지팡이 끝 궤적 (XR Origin 기준 위치, 시각)
        readonly System.Collections.Generic.List<Vector3> circlePoints = new System.Collections.Generic.List<Vector3>();
        readonly System.Collections.Generic.List<float> circleTimes = new System.Collections.Generic.List<float>();
        /// <summary>비숍: 지금까지 돈 각도 (0~1, 성공 기준 대비). 안내·진동용</summary>
        public float CircleProgress { get; private set; }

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
            circlePoints.Clear();
            circleTimes.Clear();
            CircleProgress = 0f;
        }

        /// <summary>이번 프레임의 판정. 매 프레임 부른다.</summary>
        public GestureState Evaluate(CaptureGesture gesture)
        {
            if (Debug.isDebugBuild && debugSuccess.WasPressedThisFrame()) return GestureState.Success;
            if (gesture == CaptureGesture.BowDraw) return EvaluateBow();
            if (gesture == CaptureGesture.Circle) return EvaluateCircle();
            return EvaluateSwing(gesture);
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

        /// <summary>
        /// 비숍: 지팡이 끝 궤적을 플레이어 정면에 수직인 면(오른쪽·위)에 펼쳐서, 궤적 가운데를 중심으로 몇 도 돌았는지 잰다.
        /// 크게(평균 반지름) 돌고, 가운데로 찌그러지지 않았으면(최소 반지름) 성공.
        /// </summary>
        GestureState EvaluateCircle()
        {
            Transform root = boarding.OriginRoot, head = boarding.Head;
            Transform tip = boarding.CurrentWeaponInfo.Tip != null ? boarding.CurrentWeaponInfo.Tip : boarding.WeaponHand;
            if (root == null || head == null || tip == null) return GestureState.None;

            float now = Time.time;
            circlePoints.Add(root.InverseTransformPoint(tip.position));
            circleTimes.Add(now);
            while (circleTimes.Count > 0 && now - circleTimes[0] > circleWindow) { circleTimes.RemoveAt(0); circlePoints.RemoveAt(0); }
            if (circlePoints.Count < 12) return GestureState.None;

            Vector3 f = Flat(root.InverseTransformDirection(head.forward));
            Vector3 right = Vector3.Cross(Vector3.up, f);
            // 정면 면 위 2D 좌표와 가운데
            var pts = new Vector2[circlePoints.Count];
            Vector2 c = Vector2.zero;
            for (int i = 0; i < pts.Length; i++) { pts[i] = new Vector2(Vector3.Dot(circlePoints[i], right), circlePoints[i].y); c += pts[i]; }
            c /= pts.Length;

            float sweep = 0f, rSum = 0f, rMin = float.MaxValue;
            float prev = Mathf.Atan2(pts[0].y - c.y, pts[0].x - c.x);
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 d = pts[i] - c;
                float r = d.magnitude;
                rSum += r; rMin = Mathf.Min(rMin, r);
                float a = Mathf.Atan2(d.y, d.x);
                sweep += Mathf.DeltaAngle(prev * Mathf.Rad2Deg, a * Mathf.Rad2Deg);
                prev = a;
            }
            float rMean = rSum / pts.Length;
            float turned = Mathf.Abs(sweep);
            bool round = rMin > rMean * 0.3f;   // 직선 왕복이면 가운데를 지나가 최소 반지름이 0에 가깝다
            CircleProgress = round ? Mathf.Clamp01(turned / circleSweep) * Mathf.Clamp01(rMean / circleMinRadius) : 0f;
            PeakSpeed = Mathf.Max(PeakSpeed, rMean);

            if (turned >= circleSweep && round)
            {
                if (rMean >= circleMinRadius)
                {
                    circlePoints.Clear();
                    circleTimes.Clear();
                    return GestureState.Success;
                }
                // 원은 그렸는데 작다: 약하게 (다시 크게 그리면 된다)
                if (rMean >= circleMinRadius * 0.5f && WeakOnce(true) == GestureState.Weak)
                {
                    circlePoints.Clear();
                    circleTimes.Clear();
                    return GestureState.Weak;
                }
            }
            return GestureState.None;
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
                case PieceType.Bishop: return CaptureGesture.Circle;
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
                case CaptureGesture.Circle: return "지팡이로 정면에 원을 크게 그리세요";
                default: return "창을 앞으로 곧게 찌르세요";
            }
        }
    }
}
