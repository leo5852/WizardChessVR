using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using WizardChess.Audio;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 캡처 연출 (기획 #5 "캡처 동작", #2 "수를 두는 방법과 캡처"). GameFlow에 IMovePresenter로 등록되어 연출이 끝날 때까지 턴이 넘어가지 않는다.
    /// </summary>
    /// <remarks>
    /// <para><b>탑승 기물로 잡기</b>(걸어서): 그 자리에서 바로 동작 안내 → 휘두르기 → 부서짐.</para>
    /// <para><b>다른 기물로 잡기</b>(지휘, 폰 제외): 그 기물로 갈아타며 잡힐 기물 정면 0.7m로 블링크 → 휘두르기 → 부서짐 → 도착 칸으로 블링크.
    /// 이후 그 기물에 계속 탄다. 교체 횟수에 세지 않는다.</para>
    /// <para><b>폰으로 잡기</b>(지휘): 폰이 자동으로 공격, 탑승은 그대로. 오른손 A로 건너뛸 수 있다.</para>
    /// <para><b>상대의 캡처</b>: 자동 공격 연출. 내 탑승 기물이 잡힐 때는 PlayerBoarding이 페이드로 처리한다(기획 #8).</para>
    /// <para>휘두르기는 실패가 없고 시간 제한도 없다. 약 5초가 지나면 가이드를 더 밝게 하고 안내를 다시 띄운다.
    /// 동작 중에는 포인터를 끈다.</para>
    /// <para><b>BoardView와 충돌하지 않는 방법</b>: 연출은 동시에 시작되고 BoardView는 0.4초 이동 뒤 잡힌 기물을 지운다.
    /// 그래서 시작할 때 잡힌 기물을 끄고 똑같은 대역을 세워서 그 대역으로 연출한다.</para>
    /// </remarks>
    public class CaptureCinematic : MonoBehaviour, IMovePresenter
    {
        [SerializeField] PlayerBoarding boarding;
        [SerializeField] SwingGestureDetector gesture;

        [Header("휘두르기")]
        [Tooltip("지휘로 잡을 때 잡힐 기물이 정면 몇 m에 오게 블링크할지 (기획 #5: 약 0.7m)")]
        [SerializeField] float commandStandDistance = 0.7f;
        [Tooltip("걸어서 잡을 때 잡힐 기물이 이보다 가까우면(내 몸과 겹치면) 정면으로 살짝 밀어 둔다 (m)")]
        [SerializeField] float minFrontDistance = 0.45f;
        [Tooltip("기물이 클 때(12-10 기획 변경) 위 두 거리를 칸 크기에 맞춰 늘린다: 칸 크기 × 이 값과 위 값 중 큰 쪽")]
        [SerializeField] float standDistanceInSquares = 0.8f;
        [Tooltip("이 시간(초)이 지나도 성공하지 않으면 가이드를 더 밝게 하고 안내를 다시 띄운다")]
        [SerializeField] float reemphasizeAfter = 5f;
        [Tooltip("성공 뒤 부서지는 모습을 보여 주는 시간 (초)")]
        [SerializeField] float shatterHold = 1.2f;

        [Header("자동 공격 (폰, 상대)")]
        [Tooltip("공격하는 기물이 도착할 때까지 (BoardView 이동 시간과 맞춤)")]
        [SerializeField] float attackArriveDelay = 0.4f;
        [Tooltip("부서진 뒤 기다리는 시간. 폰 공격 전체 약 2초 (기획 #5)")]
        [SerializeField] float autoAttackHold = 1.2f;

        GameFlow flow;
        readonly CaptureGuide guide = new CaptureGuide();
        InputAction skip;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            if (gesture == null) gesture = GetComponent<SwingGestureDetector>();
            skip = PlayerButtons.CreateA("CaptureSkip");
        }

        void OnEnable()
        {
            skip.Enable();
            flow = boarding != null ? boarding.Flow : FindAnyObjectByType<GameFlow>();
            if (flow != null) flow.AddPresenter(this);
        }

        void OnDisable()
        {
            skip.Disable();
            IsPlaying = false;
            guide.Hide();
            if (flow != null) flow.RemovePresenter(this);
        }

        void OnDestroy() { skip.Dispose(); }

        // ───────────────────────── 연출 ─────────────────────────

        /// <summary>
        /// 캡처 연출 중이면 true. 기획 #6: 캡처 중에는 A·B·Y를 무시한다 → 지휘 패널(Y 열기, B 뒤로)은 이 값이 true면 입력을 받지 않으면 된다.
        /// (A는 폰 공격 건너뛰기에만 여기서 쓴다)
        /// </summary>
        public static bool IsPlaying { get; private set; }

        public IEnumerator PresentMove(MoveInfo info)
        {
            if (!info.IsCapture) yield break;
            IsPlaying = true;
            try { yield return Present(info); }
            finally { IsPlaying = false; }
        }

        IEnumerator Present(MoveInfo info)
        {
            if (!info.IsCapture || boarding == null) yield break;
            BoardGeometry geo = boarding.Geometry;
            if (!geo.IsValid) yield break;

            Move m = info.Move;
            bool wasBoarded = boarding.WasBoardedBeforeMove;
            int bx = boarding.PreMoveBoardedX, by = boarding.PreMoveBoardedY;

            // 내 탑승 기물이 잡힐 때는 부서지는 모습 대신 화면을 어둡게 넘긴다 (PlayerBoarding.LostRoutine)
            if (wasBoarded && info.CaptureX == bx && info.CaptureY == by) yield break;

            bool byBoarded = wasBoarded && info.IsPlayerMove && m.FromX == bx && m.FromY == by;
            bool byCommand = wasBoarded && info.IsPlayerMove && !byBoarded && info.Mover.Type != PieceType.Pawn;

            // BoardView가 움직이기 전에 오브젝트를 찾아 둔다
            GameObject moverObject = geo.FindPieceObject(m.FromX, m.FromY);
            GameObject victim = MakeStandIn(geo.FindPieceObject(info.CaptureX, info.CaptureY));
            if (victim == null)
            {
                Sound.PlayAt(SoundIds.Shatter, geo.SquareTopWorld(info.CaptureX, info.CaptureY));
                yield break;
            }

            if (byBoarded)
            {
                // 걸어서 잡기: 걸어간 그 자리에서 바로 이어진다
                yield return null;
                yield return WaitWhileTransitioning();
                yield return EnsureInFront(victim);
                yield return PlayerStrike(info.Mover.Type, victim);
            }
            else if (byCommand)
            {
                // 지휘로 잡기: ① 그 기물로 갈아타며 잡힐 기물 정면으로 블링크
                yield return WaitWhileTransitioning();
                Vector3 victimPos = Center(victim);
                yield return boarding.BlinkRoutine(() =>
                {
                    boarding.SwitchBoardingNow(m.FromX, m.FromY, info.Mover.Type, moverObject);
                    boarding.PlaceBoardSoPointIsAhead(victimPos, StandDistance);
                });
                // ② 휘두르기
                yield return PlayerStrike(info.Mover.Type, victim);
                // ③ 도착 칸으로 블링크 (이후 그 기물에 계속 탄다)
                yield return boarding.BlinkRoutine(() =>
                {
                    boarding.SetBoardedSquare(m.ToX, m.ToY);
                    boarding.MoveSquareUnderHead(m.ToX, m.ToY);
                });
            }
            else
            {
                yield return AutoAttack(info, victim, geo);
            }
        }

        // ───────────────────────── 휘두르기 ─────────────────────────

        IEnumerator PlayerStrike(PieceType type, GameObject victim)
        {
            CaptureGesture kind = SwingGestureDetector.GestureFor(type);
            if (gesture != null) gesture.ResetState();
            boarding.Pointer?.SetEnabled(false);   // 휘두르는 동안 빛줄기가 화면을 가로지르지 않게

            string line = SwingGestureDetector.Describe(kind);
            ShowHint(line);
            guide.Show(kind, Center(victim), boarding.Head);

            float start = Time.time, nextPull = 0f;
            bool emphasized = false;
            bool wasDrawing = false;
            while (true)
            {
                guide.Tick();
                if (!emphasized && Time.time - start > reemphasizeAfter)
                {
                    emphasized = true;
                    guide.Emphasize();
                    ShowHint(line);
                }

                // 룩: 당기기 시작하면 시위 소리 (FX-04)
                bool drawing = kind == CaptureGesture.BowDraw && gesture != null && gesture.IsDrawing;
                if (drawing && !wasDrawing) Sound.PlayAt(SoundIds.BowDraw, SwingPosition());
                wasDrawing = drawing;

                // 룩: 당기는 동안 왼손 진동, 당길수록 세게
                if (drawing && Time.time >= nextPull)
                {
                    nextPull = Time.time + 0.1f;
                    PlayerHaptics.Pulse(false, Mathf.Lerp(PlayerHaptics.Weak, PlayerHaptics.Medium, gesture.DrawRatio), 0.06f);
                }

                GestureState state = gesture != null ? gesture.Evaluate(kind) : GestureState.None;
                if (state == GestureState.Success) break;
                if (state == GestureState.Weak && victim != null)
                {
                    // 약하게 휘두름: 실패처럼 보이지 않게 기물만 살짝 흔들리고 약한 진동
                    StartCoroutine(Wobble(victim.transform));
                    PlayerHaptics.Pulse(kind == CaptureGesture.BowDraw ? false : true, PlayerHaptics.Weak, 0.05f);
                }
                yield return null;
            }

            guide.Hide();
            if (boarding.Hint != null) boarding.Hint.Hide();
            boarding.Pointer?.SetEnabled(true);

            Vector3 center = Center(victim);
            if (kind == CaptureGesture.BowDraw)
            {
                Transform tip = boarding.CurrentWeaponInfo.Tip;
                BowString.FireBeam(tip != null ? tip.position : boarding.Head.position, center);
                yield return new WaitForSeconds(0.2f);
                PlayerHaptics.Both(PlayerHaptics.Strong, 0.2f);   // 룩은 양손
            }
            else
            {
                Sound.PlayAt(SoundIds.Swing, SwingPosition());   // FX-02
                PlayerHaptics.Pulse(true, PlayerHaptics.Strong, 0.2f);   // 타격: 오른손 강, 약 0.2초
            }

            Transform head = boarding.Head;
            Vector3 away = Flat(center - head.position);
            Vector3 right = Vector3.Cross(Vector3.up, away);
            Vector3 swing = kind == CaptureGesture.SlashLeft ? -right
                          : kind == CaptureGesture.DiagonalDownLeft ? (-right + Vector3.down).normalized
                          : away;
            ShatterEffect.Spawn(victim, away, swing, StyleFor(kind));

            if (gesture != null)
                Debug.Log("[WizardChess 플레이어] 캡처 동작 " + kind + " 성공, 최고 " + gesture.PeakSpeed.ToString("0.00")
                          + (kind == CaptureGesture.BowDraw ? " m (시위)" : " m/s") + ", " + (Time.time - start).ToString("0.0") + "초");
            yield return new WaitForSeconds(shatterHold);
        }

        // ───────────────────────── 자동 공격 ─────────────────────────

        /// <summary>폰으로 잡기(내 수)와 상대의 캡처. 내 폰의 공격은 A로 건너뛸 수 있다(기획 #5).</summary>
        IEnumerator AutoAttack(MoveInfo info, GameObject victim, BoardGeometry geo)
        {
            bool skippable = info.IsPlayerMove;
            float t = 0f;
            while (t < attackArriveDelay)
            {
                if (skippable && skip.WasPressedThisFrame())
                {
                    Sound.PlayAt(SoundIds.Shatter, Center(victim));
                    Destroy(victim);
                    yield break;
                }
                t += Time.deltaTime;
                yield return null;
            }

            Vector3 from = geo.SquareTopWorld(info.Move.FromX, info.Move.FromY);
            Vector3 dir = Flat(Center(victim) - from);
            if (dir == Vector3.zero) dir = geo.Forward;
            // 조각이 플레이어 쪽으로 날아오지 않게, 공격 방향과 "플레이어에게서 멀어지는 방향" 중 덜 위험한 쪽
            Vector3 away = boarding.Head != null ? Flat(Center(victim) - boarding.Head.position) : dir;
            // 상대가 잡을 때는 진동 없이 소리만 (기획 #8)
            Vector3 hit = Center(victim);
            Sound.PlayAt(SoundIds.Swing, hit);   // 공격하는 기물이 휘두름 (깨짐 소리는 ShatterEffect)
            ShatterEffect.Spawn(victim, away, dir, ShatterStyle.Plain);

            t = 0f;
            while (t < autoAttackHold)
            {
                if (skippable && skip.WasPressedThisFrame()) yield break;
                t += Time.deltaTime;
                yield return null;
            }
        }

        // ───────────────────────── 유틸 ─────────────────────────

        IEnumerator WaitWhileTransitioning()
        {
            float t = 0f;
            while (boarding.IsTransitioning && t < 3f)
            {
                t += Time.deltaTime;
                yield return null;
            }
        }

        /// <summary>걸어서 잡을 때 잡힐 기물이 내 몸과 겹치면 정면으로 살짝 밀어 둔다.</summary>
        IEnumerator EnsureInFront(GameObject victim)
        {
            Transform head = boarding.Head;
            if (victim == null || head == null) yield break;
            Vector3 c = Center(victim);
            Vector3 d = c - head.position;
            d.y = 0f;
            if (d.magnitude >= MinFrontDistance) yield break;

            Vector3 fwd = Flat(head.forward);
            Vector3 start = victim.transform.position;
            Vector3 end = start + (head.position + fwd * StandDistance - c).WithY(0f);
            for (float t = 0f; t < 0.15f; t += Time.deltaTime)
            {
                if (victim == null) yield break;
                victim.transform.position = Vector3.Lerp(start, end, t / 0.15f);
                yield return null;
            }
            if (victim != null) victim.transform.position = end;
        }

        static IEnumerator Wobble(Transform t)
        {
            if (t == null) yield break;
            Quaternion baseRot = t.rotation;
            for (float e = 0f; e < 0.3f; e += Time.deltaTime)
            {
                if (t == null) yield break;
                float a = Mathf.Sin(e * 60f) * 6f * (1f - e / 0.3f);
                t.rotation = baseRot * Quaternion.Euler(a, 0f, a * 0.5f);
                yield return null;
            }
            if (t != null) t.rotation = baseRot;
        }

        Vector3 SwingPosition()
        {
            Transform tip = boarding.CurrentWeaponInfo.Tip;
            if (tip != null) return tip.position;
            if (boarding.WeaponHand != null) return boarding.WeaponHand.position;
            return boarding.Head != null ? boarding.Head.position : transform.position;
        }

        float SquareSize => boarding != null && boarding.Geometry.IsValid ? boarding.Geometry.SquareSizeWorld : 0f;
        float StandDistance => Mathf.Max(commandStandDistance, standDistanceInSquares * SquareSize);
        float MinFrontDistance => Mathf.Max(minFrontDistance, standDistanceInSquares * 0.55f * SquareSize);

        static ShatterStyle StyleFor(CaptureGesture g)
        {
            switch (g)
            {
                case CaptureGesture.Raise: return ShatterStyle.LightFromAbove;
                case CaptureGesture.SlashLeft: return ShatterStyle.SplitInTwo;
                case CaptureGesture.BowDraw: return ShatterStyle.CollapseBack;
                case CaptureGesture.DiagonalDownLeft: return ShatterStyle.SweptAway;
                default: return ShatterStyle.KnockedBack;
            }
        }

        void ShowHint(string message)
        {
            if (boarding.Hint != null) boarding.Hint.Show(message, 0f, HintStyle.Task);
        }

        static Vector3 Center(GameObject go)
        {
            if (go == null) return Vector3.zero;
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return go.transform.position;
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.zero;
        }

        /// <summary>
        /// 기물을 숨기고 똑같이 생긴 대역을 같은 자리에 세운다. 대역에는 클릭·물리 컴포넌트가 없다.
        /// </summary>
        static GameObject MakeStandIn(GameObject original)
        {
            if (original == null) return null;

            // 원본을 먼저 끄고 복제하면 복제본도 꺼진 상태로 만들어져서, 컴포넌트를 지우기 전에 XR 상호작용이 등록되지 않는다
            original.SetActive(false);
            var standIn = Instantiate(original, original.transform.parent);
            standIn.name = original.name + "_StandIn";

            foreach (var c in standIn.GetComponentsInChildren<BoardCell>(true)) DestroyImmediate(c);
            foreach (var i in standIn.GetComponentsInChildren<XRBaseInteractable>(true)) DestroyImmediate(i);
            foreach (var rb in standIn.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
            foreach (var col in standIn.GetComponentsInChildren<Collider>(true)) DestroyImmediate(col);
            BoardGeometry.SetVisible(standIn, true);

            standIn.SetActive(true);
            // 원본은 꺼진 채로 두면 BoardView가 이동 애니메이션 뒤에 지운다
            return standIn;
        }
    }

    static class VectorExtensions
    {
        public static Vector3 WithY(this Vector3 v, float y) => new Vector3(v.x, y, v.z);
    }
}
