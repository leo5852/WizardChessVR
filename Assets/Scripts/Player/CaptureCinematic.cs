using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace WizardChess.Player
{
    /// <summary>
    /// 캡처 연출. GameFlow에 IMovePresenter로 등록되어, 연출이 끝날 때까지 턴이 넘어가지 않는다.
    /// </summary>
    /// <remarks>
    /// <para><b>내가 탄 기물이 잡는 수</b>: 무기를 기물별 동작(찌르기/내려치기/베기/휘두르기)으로 휘두를 때까지 기다린 뒤 처치.
    /// 캡처는 실패가 없는 규칙이라, 제한 시간이 지나면 자동으로 처치된다.</para>
    /// <para><b>그 밖의 캡처</b>(AI의 캡처, 지휘로 둔 캡처, 폰의 캡처): 공격자가 도착하면 자동으로 쓰러뜨린다.</para>
    /// <para><b>BoardView와 충돌하지 않는 방법</b>: 연출은 모두 동시에 시작되고, BoardView는 0.4초 이동 애니메이션이 끝나면
    /// 잡힌 기물을 바로 지운다. 그래서 연출 시작 때 잡힌 기물을 숨기고 똑같이 생긴 대역을 세워서 그 대역으로 연출한다.
    /// 원래 기물은 BoardView가 평소처럼 지우므로 BoardView 코드를 고칠 필요가 없다.</para>
    /// </remarks>
    public class CaptureCinematic : MonoBehaviour, IMovePresenter
    {
        [SerializeField] PlayerBoarding boarding;
        [SerializeField] SwingGestureDetector gesture;

        [Tooltip("자동 공격: 공격자가 도착하기까지 기다리는 시간 (BoardView 이동 시간과 맞춤)")]
        [SerializeField] float attackDelay = 0.4f;
        [Tooltip("휘두르기를 기다리는 최대 시간. 지나면 자동 처치")]
        [SerializeField] float gestureTimeout = 8f;
        [Tooltip("쓰러지는 연출 시간")]
        [SerializeField] float knockDuration = 0.6f;

        GameFlow flow;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            if (gesture == null) gesture = GetComponent<SwingGestureDetector>();
        }

        void OnEnable()
        {
            flow = boarding != null ? boarding.Flow : FindAnyObjectByType<GameFlow>();
            if (flow != null) flow.AddPresenter(this);
        }

        void OnDisable()
        {
            if (flow != null) flow.RemovePresenter(this);
        }

        public IEnumerator PresentMove(MoveInfo info)
        {
            if (!info.IsCapture || boarding == null) yield break;
            BoardGeometry geo = boarding.Geometry;
            if (!geo.IsValid) yield break;

            // 연출 시작 시점(BoardView가 움직이기 전)에 잡힐 기물을 대역으로 바꿔 둔다
            GameObject victim = MakeStandIn(geo.FindPieceObject(info.CaptureX, info.CaptureY));
            if (victim == null) yield break;

            bool wasBoarded = boarding.WasBoardedBeforeMove;
            bool playerStrikes = wasBoarded && info.IsPlayerMove
                                 && info.Move.FromX == boarding.PreMoveBoardedX && info.Move.FromY == boarding.PreMoveBoardedY;
            bool playerIsVictim = wasBoarded
                                  && info.CaptureX == boarding.PreMoveBoardedX && info.CaptureY == boarding.PreMoveBoardedY;

            if (playerStrikes)
            {
                // 레이저로 멀리 이동했으면 PlayerBoarding이 블링크로 옮기는 중일 수 있다. 끝날 때까지 기다린다.
                yield return null;
                yield return WaitWhileTransitioning();
                // 플레이어는 상대가 있던 칸에 서게 되므로, 상대가 내 몸과 겹치지 않게 살짝 앞으로 밀어 둔다
                yield return StepAwayFromPlayer(victim, geo, info);
                yield return WaitForSwing();
            }
            else
            {
                yield return new WaitForSeconds(attackDelay);
                if (playerIsVictim)
                {
                    // 내가 탄 기물이 잡힘: PlayerBoarding이 하차시키는 동안 기다렸다가, 밖에서 쓰러지는 모습을 보여준다
                    yield return WaitWhileTransitioning();
                }
            }

            Vector3 attackerFrom = geo.SquareTopWorld(info.Move.FromX, info.Move.FromY);
            Vector3 dir = Vector3.ProjectOnPlane(victim.transform.position - attackerFrom, geo.Up);
            if (dir.sqrMagnitude < 1e-6f) dir = geo.Forward;
            yield return KnockOut(victim, dir.normalized, geo.Up, geo.SquareSizeWorld);
        }

        /// <summary>대역을 플레이어 정면 0.6칸 앞으로 0.15초 동안 옮긴다.</summary>
        IEnumerator StepAwayFromPlayer(GameObject victim, BoardGeometry geo, MoveInfo info)
        {
            if (victim == null || boarding.Head == null) yield break;
            float sq = geo.SquareSizeWorld;
            Vector3 up = geo.Up;

            // 공격 방향(출발 칸 → 잡힌 칸)으로 민다. 바로 옆 칸이 아니어도 "밀려나는" 느낌이 나도록.
            Vector3 dir = Vector3.ProjectOnPlane(
                geo.SquareTopWorld(info.CaptureX, info.CaptureY) - geo.SquareTopWorld(info.Move.FromX, info.Move.FromY), up);
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.ProjectOnPlane(boarding.Head.forward, up);
            dir.Normalize();

            Vector3 start = victim.transform.position;
            Vector3 headOnBoard = boarding.Head.position - up * Vector3.Dot(boarding.Head.position - start, up);
            Vector3 end = headOnBoard + dir * (sq * 0.6f);

            for (float t = 0f; t < 0.15f; t += Time.deltaTime)
            {
                if (victim == null) yield break;
                victim.transform.position = Vector3.Lerp(start, end, t / 0.15f);
                yield return null;
            }
            if (victim != null) victim.transform.position = end;
        }

        IEnumerator WaitWhileTransitioning()
        {
            float t = 0f;
            while (boarding.IsTransitioning && t < 3f)
            {
                t += Time.deltaTime;
                yield return null;
            }
        }

        IEnumerator WaitForSwing()
        {
            SwingKind kind = SwingGestureDetector.KindFor(boarding.BoardedType);
            PlayerHint hint = boarding.Hint;
            if (hint != null) hint.Show(SwingGestureDetector.Describe(kind) + " 처치하세요!", 0f);
            PlayerHaptics.Pulse(true, 0.2f, 0.05f);
            if (gesture != null) gesture.ResetPeak();

            bool success = false;
            float elapsed = 0f;
            while (elapsed < gestureTimeout)
            {
                if (gesture != null && gesture.IsSwinging(kind))
                {
                    success = true;
                    break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (hint != null) hint.Hide();
            PlayerHaptics.Pulse(true, success ? 1f : 0.5f, success ? 0.2f : 0.1f);
            if (gesture != null)
                Debug.Log("[WizardChess] 처치 동작 " + kind + (success ? " 성공" : " 시간 초과(자동 처치)")
                          + ", 최고 속도 " + gesture.PeakSpeed.ToString("0.00") + " m/s");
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
            // 내가 타고 있던 기물이면 숨겨져 있었으므로 다시 보이게
            BoardGeometry.SetVisible(standIn, true);

            standIn.SetActive(true);
            // 원본은 꺼진 채로 두면 BoardView가 이동 애니메이션 뒤에 지운다
            return standIn;
        }

        /// <summary>뒤로 날아가며 쓰러지고 작아져서 사라진다.</summary>
        IEnumerator KnockOut(GameObject go, Vector3 dir, Vector3 up, float squareSize)
        {
            Transform t = go.transform;
            Vector3 startPos = t.position;
            Quaternion startRot = t.rotation;
            Vector3 startScale = t.localScale;
            Vector3 axis = Vector3.Cross(up, dir);

            for (float e = 0f; e < knockDuration; e += Time.deltaTime)
            {
                if (go == null) yield break;
                float k = e / knockDuration;
                float ease = 1f - (1f - k) * (1f - k);
                t.position = startPos + dir * (squareSize * 1.2f * ease) + up * (Mathf.Sin(k * Mathf.PI) * squareSize * 0.6f);
                t.rotation = Quaternion.AngleAxis(100f * ease, axis) * startRot;
                t.localScale = startScale * (k < 0.6f ? 1f : Mathf.Lerp(1f, 0f, (k - 0.6f) / 0.4f));
                yield return null;
            }
            if (go != null) Destroy(go);
        }
    }
}
