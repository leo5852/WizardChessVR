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

        [Header("자동 공격: 상대가 잡을 때, 내 폰이 잡을 때 (기획 #8 잡기, #5 폰 자동 공격)")]
        [Tooltip("폰·킹처럼 한 칸 가는 이동 시간 (초)")]
        [SerializeField] float moveSecondsShort = 0.8f;
        [Tooltip("룩·비숍·퀸은 한 칸 더 갈 때마다 이만큼 길어진다 (최대 moveSecondsMax)")]
        [SerializeField] float moveSecondsPerSquare = 0.12f;
        [SerializeField] float moveSecondsMax = 1.5f;
        [SerializeField] float knightMoveSeconds = 1f;
        [Tooltip("잡힐 기물 바로 앞: 칸 크기 × 이 값만큼 떨어진 곳에서 멈춰 공격한다")]
        [SerializeField] float stopBeforeInSquares = 0.8f;
        [Tooltip("무기를 공격 자세로 드는 시간 / 휘두르는 시간 (초)")]
        [SerializeField] float readySeconds = 0.2f;
        [SerializeField] float swingSeconds = 0.35f;
        [Tooltip("부서진 뒤 기다렸다가 그 칸으로 들어간다 (초)")]
        [SerializeField] float afterHitSeconds = 0.5f;
        [SerializeField] float enterSeconds = 0.35f;
        [Tooltip("내 탑승 기물을 잡을 때 잡는 기물이 내 앞 몇 m까지 다가오는지")]
        [SerializeField] float lostApproachDistance = 1f;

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
            LostAttackApproaching = false;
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

        /// <summary>
        /// 내 탑승 기물이 잡힐 때, 잡는 기물이 내 앞까지 다가와 무기를 드는 중이면 true (기획 #8).
        /// PlayerBoarding.LostRoutine은 이게 끝난 뒤에 화면을 어둡게 넘긴다.
        /// </summary>
        public static bool LostAttackApproaching { get; private set; }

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

            // 내 탑승 기물이 잡힐 때는 부서지는 모습 대신, 잡는 기물이 다가와 무기를 든 뒤 화면을 어둡게 넘긴다
            // (기획 #8, 어둡게 넘기기는 PlayerBoarding.LostRoutine)
            if (wasBoarded && info.CaptureX == bx && info.CaptureY == by)
            {
                yield return LostAttack(info, geo);
                yield break;
            }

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
                // 비숍: 원을 그려 나가는 동안 오른손 진동, 다 그려 갈수록 세게
                if (kind == CaptureGesture.Circle && gesture != null && gesture.CircleProgress > 0.25f && Time.time >= nextPull)
                {
                    nextPull = Time.time + 0.15f;
                    PlayerHaptics.Pulse(true, Mathf.Lerp(PlayerHaptics.Weak, PlayerHaptics.Medium, gesture.CircleProgress), 0.04f);
                }

                if (GamePause.IsPaused) { yield return null; continue; }   // 일시정지 중에는 휘둘러도(메뉴를 누르려고) 판정하지 않는다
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
            Vector3 orbDirection = Vector3.zero;
            if (kind == CaptureGesture.BowDraw)
            {
                // 걸려 있던 화살이 빛줄기를 끌며 날아간다
                Transform tip = boarding.CurrentWeaponInfo.Tip;
                BowString bow = boarding.CurrentWeapon != null ? boarding.CurrentWeapon.GetComponent<BowString>() : null;
                BowString.FireArrow(bow, tip != null ? tip.position : boarding.Head.position, center);
                yield return new WaitForSeconds(0.2f);
                PlayerHaptics.Both(PlayerHaptics.Strong, 0.2f);   // 룩은 양손
            }
            else if (kind == CaptureGesture.Circle)
            {
                // 비숍: 지팡이 끝에서 빛 구체가 나가 기물 주위를 돌다 내리꽂힌다
                Transform tip = boarding.CurrentWeaponInfo.Tip;
                PlayerHaptics.Pulse(true, PlayerHaptics.Medium, 0.1f);
                MagicOrb orb = MagicOrb.Launch(tip != null ? tip.position : SwingPosition(), VictimBounds(victim), SideGlow(boarding.Flow != null ? boarding.Flow.PlayerColor : PieceColor.White), SquareSize / 1.0625f);
                while (!orb.Done) yield return null;
                orbDirection = orb.HitDirection;
                PlayerHaptics.Pulse(true, PlayerHaptics.Strong, 0.2f);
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
                          : kind == CaptureGesture.Circle && orbDirection != Vector3.zero ? orbDirection
                          : away;
            ShatterEffect.Spawn(victim, away, swing, StyleFor(kind));

            if (gesture != null)
                Debug.Log("[WizardChess 플레이어] 캡처 동작 " + kind + " 성공, 최고 " + gesture.PeakSpeed.ToString("0.00")
                          + (kind == CaptureGesture.BowDraw ? " m (시위)" : " m/s") + ", " + (Time.time - start).ToString("0.0") + "초");
            yield return new WaitForSeconds(shatterHold);
        }

        // ───────────────────────── 자동 공격 ─────────────────────────

        /// <summary>폰으로 잡기(내 수)와 상대의 캡처. 내 폰의 공격은 A로 건너뛸 수 있다(기획 #5).</summary>
        /// <summary>
        /// 자동 공격 (기획 #8 "잡기와 특수 수", #5 폰 자동 공격): 잡는 기물이 잡힐 기물 바로 앞까지 미끄러져 와서
        /// 무기로 한 번 공격 → 잡힌 기물이 부서짐 → 잡은 기물이 그 칸에 들어간다.
        /// 상대 턴은 건너뛰기가 없고, 내 폰의 자동 공격만 A로 건너뛴다. 상대가 잡을 때는 진동 없이 소리만.
        /// </summary>
        /// <remarks>BoardView는 진짜 기물을 0.4초 만에 도착 칸으로 옮기므로, 진짜는 꺼 두고 똑같은 대역으로 연출한다.</remarks>
        IEnumerator AutoAttack(MoveInfo info, GameObject victim, BoardGeometry geo)
        {
            bool skippable = info.IsPlayerMove;
            Move m = info.Move;
            Attacker a = PrepareAttacker(geo, m, info.Mover.Type, info.Mover.Color, Center(victim));
            if (a == null)
            {
                ShatterNow(victim, geo.SquareTopWorld(m.FromX, m.FromY), info.Mover.Type);
                yield break;
            }

            bool skipped = false;
            System.Func<bool> skipNow = () => skipped || (skipped = skippable && !GamePause.IsPaused && skip.WasPressedThisFrame());

            // ① 잡힐 기물 바로 앞까지 (앙파상은 대각선 칸까지 간 뒤 옆을 공격)
            float sq = geo.SquareSizeWorld;
            Vector3 victimFlat = victim.transform.position;
            Vector3 final = a.Start + (geo.SquareTopWorld(m.ToX, m.ToY) - geo.SquareTopWorld(m.FromX, m.FromY));
            Vector3 approach = m.IsEnPassant ? final : StopBefore(a.Start, victimFlat, stopBeforeInSquares * sq);
            yield return Slide(a, approach, MoveSeconds(info.Mover.Type, a.Start, approach, sq), skipNow);

            // ② 무기로 한 번 공격 → 부서짐
            a.Face(Flat(Center(victim) - a.Root.transform.position));
            if (!skipNow()) yield return Pose(a, a.Ready, readySeconds, skipNow);
            if (!skipNow()) yield return Strike(a, victim, skipNow);
            if (victim != null) ShatterNow(victim, a.Root.transform.position, info.Mover.Type);

            // ③ 잠깐 뒤 그 칸으로 들어간다
            if (!skipNow()) yield return Wait(afterHitSeconds, skipNow);
            if (!skipNow()) yield return Slide(a, final, enterSeconds, skipNow);
            a.Finish();
        }

        /// <summary>
        /// 내 탑승 기물이 잡힐 때 (기획 #8): 잡는 기물이 내 앞까지 다가와 무기를 든다.
        /// 그다음 PlayerBoarding.LostRoutine이 0.5초에 걸쳐 어둡게 넘기고, 어두운 동안 대역을 치운다.
        /// </summary>
        IEnumerator LostAttack(MoveInfo info, BoardGeometry geo)
        {
            Transform head = boarding.Head;
            Move m = info.Move;
            Attacker a = head != null ? PrepareAttacker(geo, m, info.Mover.Type, info.Mover.Color, head.position) : null;
            if (a == null) yield break;
            LostAttackApproaching = true;
            try
            {
                float sq = geo.SquareSizeWorld;
                Vector3 me = head.position;
                me.y = a.Start.y;
                Vector3 approach = StopBefore(a.Start, me, lostApproachDistance);
                yield return Slide(a, approach, MoveSeconds(info.Mover.Type, a.Start, approach, sq), null);
                a.Face(Flat(head.position - a.Root.transform.position));
                yield return Pose(a, a.Ready, readySeconds * 1.5f, null);   // 무기를 든다
                if (a.Bow != null) yield return PullBow(a, 0.3f, 0.4f, null);   // 룩: 나를 겨누고 시위를 당긴다
                yield return new WaitForSeconds(0.15f);
            }
            finally { LostAttackApproaching = false; }

            // 화면이 다 어두워질 때까지 기다렸다가 치운다
            float t = 0f;
            while (!boarding.IsTransitioning && t < 1f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(0.6f);
            a.Finish();
        }

        // ───────────────────────── 공격하는 기물 (대역 + 무기) ─────────────────────────

        /// <summary>공격하는 기물의 대역과 손에 든 무기. 무기는 기물 오른쪽 옆구리(키의 55%)에서 앞을 향한다.</summary>
        class Attacker
        {
            public GameObject Original, Root;
            public Transform Pivot;
            public WeaponInstance Weapon;
            public CaptureGesture Kind;
            public bool Pawn;
            public BowString Bow;   // 룩: 시위와 화살 (상대 진영 화살)
            public PieceColor Color;
            public Vector3 Start;
            public Quaternion Facing = Quaternion.identity;
            public Vector3 PivotLocalBase;
            public float Square;

            // 무기 자세 (공격 방향 기준 오일러: x = 아래로 숙임, y = 오른쪽으로 돌림)
            public Vector3 Carry => new Vector3(55f, 0f, 0f);
            public Vector3 Ready => Pose(true);
            public Vector3 Hit => Pose(false);

            Vector3 Pose(bool start)
            {
                if (Pawn) return start ? new Vector3(15f, 65f, 0f) : new Vector3(20f, -60f, 0f);
                switch (Kind)
                {
                    case CaptureGesture.Raise: return start ? new Vector3(60f, 0f, 0f) : new Vector3(-75f, 0f, 0f);
                    case CaptureGesture.SlashLeft: return start ? new Vector3(10f, 75f, 0f) : new Vector3(10f, -75f, 0f);
                    case CaptureGesture.Circle: return start ? new Vector3(-40f, 0f, 0f) : new Vector3(-25f, 0f, 0f);   // 지팡이를 앞으로 치켜든다
                    case CaptureGesture.BowDraw: return Vector3.zero;
                    default: return new Vector3(8f, 0f, 0f);   // 찌르기: 자세는 그대로, 앞으로 내지른다
                }
            }

            public void Face(Vector3 dir)
            {
                if (dir == Vector3.zero || Pivot == null) return;
                Facing = Quaternion.LookRotation(dir, Vector3.up);
                // 오른쪽 옆구리 위치도 새 방향에 맞춘다
                Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                Pivot.position = Root.transform.position + Vector3.up * PivotLocalBase.y + right * PivotLocalBase.x;
            }

            public void SetPose(Vector3 euler, float thrust)
            {
                if (Pivot == null) return;
                Pivot.rotation = Facing * Quaternion.Euler(euler);
                if (Weapon.Root != null) Weapon.Root.transform.localPosition = new Vector3(0f, 0f, thrust);
            }

            public void Finish()
            {
                if (Root != null) Object.Destroy(Root);
                if (Original != null) Original.SetActive(true);   // BoardView가 이미 도착 칸에 옮겨 두었다
                Root = null;
            }
        }

        Attacker PrepareAttacker(BoardGeometry geo, Move m, PieceType type, PieceColor color, Vector3 target)
        {
            GameObject original = geo.FindPieceObject(m.FromX, m.FromY);
            GameObject standIn = MakeStandIn(original);
            if (standIn == null) return null;

            var a = new Attacker
            {
                Original = original,
                Root = standIn,
                Kind = SwingGestureDetector.GestureFor(type),
                Pawn = type == PieceType.Pawn,
                Color = color,
                Start = standIn.transform.position,
                Square = geo.SquareSizeWorld,
            };

            // 무기: 사람 크기 기물(칸 약 1.06m) 기준 실제 크기. 칸이 작으면 같이 줄인다. 폰은 장검을 짧게 (폰의 검)
            a.Weapon = boarding.CreateWeapon(a.Pawn ? PieceType.Queen : type, color);
            if (a.Weapon.Root == null) return a;
            float scale = Mathf.Clamp(a.Square / 1.0625f, 0.15f, 1.5f) * (a.Pawn ? 0.6f : 1f);

            Bounds b = RendererBounds(standIn);
            a.PivotLocalBase = new Vector3(0.3f * a.Square, b.min.y - standIn.transform.position.y + b.size.y * 0.55f, 0f);
            var pivot = new GameObject("AttackerWeaponPivot").transform;
            pivot.SetParent(standIn.transform, true);
            a.Pivot = pivot;
            a.Weapon.Root.transform.SetParent(pivot, false);
            a.Weapon.Root.transform.localScale = Vector3.one * scale;
            // 룩: 활에 시위와 화살을 단다 (모델 시위는 빼 두었으므로 BowString이 그린다)
            if (a.Weapon.BowTop != null && a.Weapon.BowBottom != null)
            {
                a.Bow = a.Weapon.Root.AddComponent<BowString>();
                a.Bow.top = a.Weapon.BowTop;
                a.Bow.bottom = a.Weapon.BowBottom;
                WeaponLibrary library = WeaponLibrary.Load();
                a.Bow.arrowPrefab = library != null ? library.Arrow(color) : null;
            }
            a.Face(Flat(target - a.Start));
            a.SetPose(a.Carry, 0f);
            return a;
        }

        IEnumerator Slide(Attacker a, Vector3 to, float seconds, System.Func<bool> skipNow)
        {
            Vector3 from = a.Root.transform.position;
            to.y = from.y;
            if ((to - from).sqrMagnitude < 1e-4f) yield break;
            a.Face(Flat(to - from));
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (a.Root == null) yield break;
                if (skipNow != null && skipNow()) { a.Root.transform.position = to; yield break; }
                a.Root.transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            if (a.Root != null) a.Root.transform.position = to;
        }

        IEnumerator Pose(Attacker a, Vector3 euler, float seconds, System.Func<bool> skipNow)
        {
            if (a.Pivot == null) yield break;
            Quaternion from = Quaternion.Inverse(a.Facing) * a.Pivot.rotation;
            Quaternion to = Quaternion.Euler(euler);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (a.Pivot == null || (skipNow != null && skipNow())) yield break;
                a.Pivot.rotation = a.Facing * Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            a.SetPose(euler, 0f);
        }

        /// <summary>
        /// 무기로 한 번 공격. 룩은 화살을 걸어 시위를 당겼다 놓고(화살이 빛줄기를 끌며 날아감),
        /// 비숍은 지팡이로 원을 그려 빛 구체를 날린다(기물 주위를 돌다 내리꽂힘).
        /// </summary>
        IEnumerator Strike(Attacker a, GameObject victim, System.Func<bool> skipNow)
        {
            Vector3 hitPoint = Center(victim);
            if (!a.Pawn && a.Kind == CaptureGesture.BowDraw)
            {
                Sound.PlayAt(SoundIds.BowDraw, a.Pivot.position);
                if (a.Bow != null) yield return PullBow(a, 0.35f, 0.45f, skipNow);
                else yield return Wait(0.45f, skipNow);
                if (!skipNow()) yield return Wait(0.1f, skipNow);
                Transform tip = a.Weapon.Tip;
                BowString.FireArrow(a.Bow, tip != null ? tip.position : a.Pivot.position, hitPoint);
                yield return Wait(0.2f, skipNow);
                yield break;
            }
            if (!a.Pawn && a.Kind == CaptureGesture.Circle)
            {
                // 지팡이 끝으로 원을 한 바퀴 그린 뒤 구체를 날린다
                const float circleSeconds = 0.6f;
                for (float t = 0f; t < circleSeconds; t += Time.deltaTime)
                {
                    if (a.Pivot == null || skipNow()) break;
                    float ang = t / circleSeconds * Mathf.PI * 2f;
                    a.SetPose(a.Ready + new Vector3(Mathf.Sin(ang) * 22f, Mathf.Cos(ang) * 22f - 22f, 0f), 0f);
                    yield return null;
                }
                a.SetPose(a.Ready, 0f);
                Transform tip = a.Weapon.Tip;
                MagicOrb orb = MagicOrb.Launch(tip != null ? tip.position : a.Pivot.position, VictimBounds(victim), SideGlow(a.Color), a.Square / 1.0625f);
                while (!orb.Done)
                {
                    if (skipNow()) { orb.Finish(); break; }
                    yield return null;
                }
                yield break;
            }

            Sound.PlayAt(SoundIds.Swing, a.Pivot.position);   // 휘두르는 소리 (상대가 잡을 때는 진동 없이 소리만, 기획 #8)
            bool thrust = !a.Pawn && a.Kind == CaptureGesture.Thrust;
            for (float t = 0f; t < swingSeconds; t += Time.deltaTime)
            {
                if (a.Pivot == null || skipNow()) yield break;
                float k = Mathf.SmoothStep(0f, 1f, t / swingSeconds);
                if (thrust) a.SetPose(a.Ready, Mathf.Sin(k * Mathf.PI) * 0.45f * a.Square);
                else a.SetPose(Vector3.Lerp(a.Ready, a.Hit, k), 0f);
                yield return null;
            }
            a.SetPose(a.Hit, 0f);
        }

        /// <summary>상대 룩: 화살을 걸고 시위를 활 뒤쪽으로 pull(m)까지 당긴다</summary>
        IEnumerator PullBow(Attacker a, float pull, float seconds, System.Func<bool> skipNow)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (a.Bow == null || (skipNow != null && skipNow())) break;
                a.Bow.scriptedPull = Mathf.Lerp(0.02f, pull, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            if (a.Bow != null) a.Bow.scriptedPull = pull;
        }

        /// <summary>진영 발광 색 (기물·무기 룬과 같은 계열): 백 금색, 흑 시안</summary>
        static Color SideGlow(PieceColor color) => color == PieceColor.Black ? new Color(0.35f, 1f, 1f) : new Color(1f, 0.82f, 0.4f);

        static Bounds VictimBounds(GameObject go) => RendererBounds(go);

        void ShatterNow(GameObject victim, Vector3 attackerPos, PieceType attackerType)
        {
            if (victim == null) return;
            Vector3 c = Center(victim);
            Vector3 dir = Flat(c - attackerPos);
            // 조각이 플레이어 쪽으로 날아오지 않게
            Vector3 away = boarding.Head != null ? Flat(c - boarding.Head.position) : dir;
            if (dir == Vector3.zero) dir = away;
            ShatterEffect.Spawn(victim, away, dir, StyleFor(SwingGestureDetector.GestureFor(attackerType)));
        }

        float MoveSeconds(PieceType type, Vector3 from, Vector3 to, float square)
        {
            if (type == PieceType.Knight) return knightMoveSeconds;
            float squares = Flat(to - from) == Vector3.zero ? 0f : Vector3.Distance(new Vector3(from.x, 0, from.z), new Vector3(to.x, 0, to.z)) / Mathf.Max(0.01f, square);
            return Mathf.Clamp(moveSecondsShort + Mathf.Max(0f, squares - 1f) * moveSecondsPerSquare, moveSecondsShort, moveSecondsMax);
        }

        static Vector3 StopBefore(Vector3 from, Vector3 target, float distance)
        {
            Vector3 d = target - from;
            d.y = 0f;
            if (d.magnitude <= distance) return from;   // 이미 바로 앞이면 그 자리에서 공격
            return from + d - d.normalized * distance;
        }

        static IEnumerator Wait(float seconds, System.Func<bool> skipNow)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (skipNow != null && skipNow()) yield break;
                yield return null;
            }
        }

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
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
                case CaptureGesture.Circle: return ShatterStyle.SweptAway;   // 구체가 내리꽂힌 방향으로 쓸려 흩어진다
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
            CopyPropertyBlocks(original, standIn);

            standIn.SetActive(true);
            // 원본은 꺼진 채로 두면 BoardView가 이동 애니메이션 뒤에 지운다
            return standIn;
        }

        /// <summary>
        /// 렌더러별 MaterialPropertyBlock(기물 발광 색·번짐, PieceGlow)은 복제되지 않는다.
        /// 그대로 두면 PieceGlow가 다시 찾을 때까지(최대 0.5초) 대역만 재질 기본 발광으로 보여 깜빡이므로 원본 값을 옮겨 준다.
        /// </summary>
        static void CopyPropertyBlocks(GameObject from, GameObject to)
        {
            var src = from.GetComponentsInChildren<Renderer>(true);
            var dst = to.GetComponentsInChildren<Renderer>(true);
            if (src.Length != dst.Length) return;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < src.Length; i++)
            {
                if (!src[i].HasPropertyBlock()) continue;
                src[i].GetPropertyBlock(block);
                dst[i].SetPropertyBlock(block);
            }
        }
    }

    static class VectorExtensions
    {
        public static Vector3 WithY(this Vector3 v, float y) => new Vector3(v.x, y, v.z);
    }
}
