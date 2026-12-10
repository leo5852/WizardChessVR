using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using WizardChess.Audio;
using WizardChess.Core;
using WizardChess.Environment;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 대기 공간의 떠다니는 기물: 판의 기물 32개가 홀 위 공중을 천천히 날아다니고,
    /// 대국을 시작하면 하나씩 날아 내려와 자기 칸에 앉는다.
    /// </summary>
    /// <remarks>
    /// <para>날아다니는 것은 판 기물의 복제본이다. 그동안 판의 진짜 기물은 숨겨 둔다(렌더러만 끔. 크기 측정·칸 계산은 그대로 된다).
    /// 다 앉으면 복제본을 지우고 진짜 기물을 다시 보인다.</para>
    /// <para>기획 #4는 기물이 하늘에서 떨어져 자기 칸에 놓인다고 정했다. 여기서는 떠다니던 기물이 내려앉는 것으로 대신한다.
    /// 착지는 조금씩 어긋나게 해서 착지 소리가 이어지게 한다.</para>
    /// <para>시작 대기(IGameStartGate)라 다 앉기 전에는 첫 턴이 시작되지 않는다. 탑승 기물 고르기(PlayerBoarding)도
    /// <see cref="IsArriving"/>가 끝나길 기다렸다가 시작한다.</para>
    /// </remarks>
    public class LobbyPieces : MonoBehaviour, IGameStartGate
    {
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardView boardView;

        [Header("떠다니기")]
        [Tooltip("떠다닐 때 크기 (판 위 크기 대비). 내려앉으면서 원래 크기로 돌아온다")]
        [SerializeField] float floatScale = 0.45f;
        [Tooltip("판 가운데에서 떠다니는 거리 (m, 최소·최대)")]
        [SerializeField] Vector2 radiusRange = new Vector2(3.5f, 8f);
        [Header("떠다니는 높이 (바닥에서, m)")]
        [Tooltip("가장 낮게 나는 높이 (m). 기물마다 최저~최고 사이에서 하나씩 정해진다")]
        [SerializeField, Min(0f)] float minHeight = 1.2f;
        [Tooltip("가장 높게 나는 높이 (m)")]
        [SerializeField, Min(0f)] float maxHeight = 4f;
        [Tooltip("이 거리(m, 수평) 안으로 머리에 다가오면 머리 위로 비켜 올라간다. 0이면 비키지 않는다")]
        [SerializeField, Min(0f)] float headClearance = 1.4f;
        [Tooltip("나는 빠르기 (m/s, 최소·최대)")]
        [SerializeField] Vector2 speedRange = new Vector2(0.5f, 1.1f);
        [Tooltip("날며 흔들리는 각도 (도)")]
        [SerializeField] float flutterDegrees = 7f;
        [Tooltip("도는 방향으로 기우는 각도 (도)")]
        [SerializeField] float bankDegrees = 14f;

        [Header("내려앉기")]
        [Tooltip("기물 하나가 내려앉는 시간 (초)")]
        [SerializeField] float arrivalDuration = 1.4f;
        [Tooltip("기물끼리 출발 간격 (초)")]
        [SerializeField] float arrivalStagger = 0.06f;
        [Tooltip("내려앉기 직전 칸 위 높이 (칸 한 변 대비)")]
        [SerializeField] float approachHeightInSquares = 2.5f;

        /// <summary>떠다니던 기물이 판으로 내려앉는 중</summary>
        public static bool IsArriving { get; private set; }

        /// <summary>대기 공간에서 기물이 떠다니는 중 (내려앉는 중 포함)</summary>
        public bool IsActive => root != null;

        class Floater
        {
            public Transform t;
            public PieceColor color;
            public PieceType type;
            public float radius, height, angle, angularSpeed;
            public float wobbleSpeedR, wobbleSpeedH, phaseR, phaseH, flutterSpeed, flutterPhase, spin;
            public bool claimed;
            public bool flying;   // 판으로 내려가는 중 (떠다니기 멈춤)
        }

        readonly List<Floater> floaters = new List<Floater>();
        readonly HashSet<Renderer> hiddenReal = new HashSet<Renderer>();
        // 숨긴 진짜 기물의 콜라이더도 끈다. 켜 두면 플레이어 바로 앞 킹(1.7m)이 메뉴로 가는 레이를 가로챈다
        readonly HashSet<Collider> disabledReal = new HashSet<Collider>();
        bool hideReal;
        Transform root;
        Vector3 center;
        float time;

        void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
        }

        void OnEnable()
        {
            if (gameFlow == null) return;
            gameFlow.AddStartGate(this);
            gameFlow.OnGameStarted += HandleGameStarted;
        }

        void OnDisable()
        {
            if (gameFlow != null)
            {
                gameFlow.RemoveStartGate(this);
                gameFlow.OnGameStarted -= HandleGameStarted;
            }
            if (IsArriving) Finish();
        }

        // ───────────────────────── 떠다니기 ─────────────────────────

        /// <summary>판의 기물을 복제해 공중에 띄우고, 판의 진짜 기물은 숨긴다.</summary>
        /// <param name="hallCenter">떠다니는 중심 (바닥 높이)</param>
        public void BeginFloating(Vector3 hallCenter)
        {
            if (root != null || boardView == null) return;
            center = hallCenter;
            root = new GameObject("LobbyPieces").transform;

            // 복제할 때 XR 상호작용이 등록되지 않게 꺼진 부모 아래에서 만들고 정리한다
            var holder = new GameObject("LobbyPieceHolder");
            holder.SetActive(false);
            var rng = new System.Random();
            foreach (var cell in RealPieces())
            {
                Piece piece = gameFlow.GetPiece(cell.X, cell.Y);
                if (piece.IsEmpty) continue;
                var f = MakeFloater(cell.gameObject, piece, holder.transform, rng);
                floaters.Add(f);
            }
            Destroy(holder);
            PieceGlow.Include(root);

            hideReal = true;
            HideRealPieces();
            Debug.Log("[WizardChess 대기 공간] 떠다니는 기물 " + floaters.Count + "개");
        }

        Floater MakeFloater(GameObject source, Piece piece, Transform holder, System.Random rng)
        {
            var clone = Instantiate(source, holder);
            clone.name = "Floating_" + piece.Color + "_" + piece.Type;
            foreach (var i in clone.GetComponentsInChildren<XRBaseInteractable>(true)) DestroyImmediate(i);
            foreach (var c in clone.GetComponentsInChildren<BoardCell>(true)) DestroyImmediate(c);
            foreach (var c in clone.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 공중 32개의 그림자는 Quest에 무겁다
            }

            float baseScale = source.transform.lossyScale.x;
            clone.transform.SetParent(root, false);
            clone.transform.localScale = Vector3.one * baseScale * floatScale;

            float R(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)rng.NextDouble());
            var f = new Floater
            {
                t = clone.transform,
                color = piece.Color,
                type = piece.Type,
                radius = R(radiusRange),
                height = R(new Vector2(minHeight, Mathf.Max(minHeight, maxHeight))),
                angle = (float)(rng.NextDouble() * Mathf.PI * 2f),
                wobbleSpeedR = R(new Vector2(0.15f, 0.4f)),
                wobbleSpeedH = R(new Vector2(0.2f, 0.5f)),
                phaseR = (float)(rng.NextDouble() * 10f),
                phaseH = (float)(rng.NextDouble() * 10f),
                flutterSpeed = R(new Vector2(0.6f, 1.2f)),
                flutterPhase = (float)(rng.NextDouble() * 10f),
                spin = R(new Vector2(-12f, 12f)),
            };
            // 각속도 = 선속도 / 반지름. 절반쯤은 반대로 돌아 서로 엇갈려 지나간다
            float dir = rng.NextDouble() < 0.5 ? -1f : 1f;
            f.angularSpeed = dir * R(speedRange) / f.radius;
            Place(f, 0f, out Vector3 pos, out Quaternion rot);
            f.t.SetPositionAndRotation(pos, rot);
            return f;
        }

        /// <summary>t초의 자리: 원을 돌며 반지름·높이가 천천히 출렁이고, 도는 쪽으로 기울며 살짝 흔들린다.</summary>
        void Place(Floater f, float t, out Vector3 pos, out Quaternion rot)
        {
            float a = f.angle + f.angularSpeed * t;
            float r = f.radius + Mathf.Sin(t * f.wobbleSpeedR + f.phaseR) * 0.6f;
            float h = f.height + Mathf.Sin(t * f.wobbleSpeedH + f.phaseH) * 0.5f;
            pos = center + new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);

            // 낮게 날다 머리에 다가오면 머리 위로 부드럽게 넘어간다 (얼굴을 뚫고 지나가지 않게)
            if (headClearance > 0f && head != null)
            {
                Vector3 d = pos - head.position;
                d.y = 0f;
                float near = 1f - Mathf.Clamp01(d.magnitude / headClearance);
                float over = head.position.y + 0.8f;
                if (near > 0f && pos.y < over) pos.y = Mathf.Lerp(pos.y, over, near * near * (3f - 2f * near));
            }

            // 나아가는 방향 (원의 접선)
            Vector3 tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * Mathf.Sign(f.angularSpeed);
            float flutter = Mathf.Sin(t * f.flutterSpeed * Mathf.PI * 2f + f.flutterPhase) * flutterDegrees;
            float bank = -Mathf.Sign(f.angularSpeed) * bankDegrees;
            rot = Quaternion.LookRotation(tangent, Vector3.up)
                  * Quaternion.Euler(flutter * 0.6f, f.spin * t, bank + flutter);
        }

        Transform head;

        void Update()
        {
            if (root == null) return;
            if (head == null && Camera.main != null) head = Camera.main.transform;
            time += Time.deltaTime;
            foreach (var f in floaters)
            {
                if (f.t == null || f.flying) continue;
                Place(f, time, out Vector3 pos, out Quaternion rot);
                f.t.SetPositionAndRotation(pos, rot);
            }
        }

        void LateUpdate()
        {
            // 새 판으로 다시 만들어진 기물이나 다른 스크립트가 다시 켠 기물도 떠다니는 동안은 숨긴다
            if (hideReal) HideRealPieces();
        }

        IEnumerable<BoardCell> RealPieces()
        {
            if (boardView == null) yield break;
            foreach (Transform child in boardView.transform)
            {
                var cell = child.GetComponent<BoardCell>();
                if (cell != null && !child.name.StartsWith("Square_")) yield return cell;
            }
        }

        void HideRealPieces()
        {
            foreach (var cell in RealPieces())
                foreach (var r in cell.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled) continue;
                    r.enabled = false;
                    hiddenReal.Add(r);
                }
            foreach (var cell in RealPieces())
                foreach (var c in cell.GetComponentsInChildren<Collider>())
                {
                    if (!c.enabled) continue;
                    c.enabled = false;
                    disabledReal.Add(c);
                }
        }

        void ShowRealPieces()
        {
            foreach (var r in hiddenReal) if (r != null) r.enabled = true;
            hiddenReal.Clear();
            foreach (var c in disabledReal) if (c != null) c.enabled = true;
            disabledReal.Clear();
        }

        // ───────────────────────── 내려앉기 ─────────────────────────

        void HandleGameStarted()
        {
            // 대기 공간에서 시작한 판만 (대국 중 새 판, 개발자 도구 판 교체는 그대로)
            if (root == null || IsArriving) return;
            IsArriving = true;
            StartCoroutine(Arrive());
        }

        public IEnumerator BeforeFirstTurn()
        {
            while (IsArriving) yield return null;
        }

        IEnumerator Arrive()
        {
            // BoardView가 새 판의 기물을 만들고(이번 프레임), 탑승 쪽이 보드를 진영에 맞게 깔 때까지(다음 프레임) 기다린다
            yield return null;
            yield return null;
            yield return null;

            var targets = new List<BoardCell>(RealPieces());
            // 섞어서 여기저기서 하나씩 내려오게
            var rng = new System.Random();
            for (int i = targets.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (targets[i], targets[j]) = (targets[j], targets[i]);
            }

            int running = 0;
            float delay = 0f;
            float squareWorld = EstimateSquareSize();
            var holder = new GameObject("LobbyPieceHolder");
            holder.SetActive(false);
            foreach (var cell in targets)
            {
                Piece piece = gameFlow.GetPiece(cell.X, cell.Y);
                if (piece.IsEmpty) continue;
                Floater f = Claim(piece);
                if (f == null)
                {
                    // 개발용 배치처럼 떠다니던 것과 기물 구성이 다르면 위에서 새로 만들어 내려보낸다
                    f = MakeFloater(cell.gameObject, piece, holder.transform, rng);
                    f.t.position = cell.transform.position + Vector3.up * maxHeight;
                    f.claimed = true;
                    floaters.Add(f);
                }
                running++;
                StartCoroutine(FlyTo(f, cell.transform, delay, squareWorld, () => running--));
                delay += arrivalStagger;
            }
            Destroy(holder);

            // 남은 것(판에 없는 기물)은 위로 날아가며 작아져 사라진다
            foreach (var f in floaters)
            {
                if (f.claimed || f.t == null) continue;
                running++;
                StartCoroutine(FlyAway(f, () => running--));
            }

            while (running > 0) yield return null;
            Finish();
        }

        Floater Claim(Piece piece)
        {
            foreach (var f in floaters)
                if (!f.claimed && f.t != null && f.color == piece.Color && f.type == piece.Type)
                {
                    f.claimed = true;
                    return f;
                }
            return null;
        }

        IEnumerator FlyTo(Floater f, Transform target, float delay, float squareWorld, System.Action done)
        {
            // 출발 전까지는 하던 대로 떠다닌다 (Update가 움직인다)
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (f.t == null || target == null) { done(); yield break; }
            f.flying = true;

            Vector3 p0 = f.t.position;
            Quaternion r0 = f.t.rotation;
            float s0 = f.t.localScale.x;
            // 지나가는 길: 떠 있던 자리 → 칸 바로 위 → 칸. 칸 위에서 수직으로 내려앉는다
            Vector3 lift = Vector3.up * (approachHeightInSquares * squareWorld);
            Vector3 c1 = p0 + (target.position + lift - p0) * 0.35f + Vector3.up * 1.5f;
            float t = 0f;
            while (t < 1f)
            {
                if (f.t == null || target == null) { done(); yield break; }
                t = Mathf.Min(1f, t + Time.deltaTime / arrivalDuration);
                float e = Mathf.SmoothStep(0f, 1f, t);
                Vector3 end = target.position;
                Vector3 pos;
                if (e < 0.75f)
                {
                    float u = e / 0.75f;
                    // 2차 베지에: 떠 있던 자리 → 칸 위
                    pos = (1 - u) * (1 - u) * p0 + 2 * (1 - u) * u * c1 + u * u * (end + lift);
                }
                else
                {
                    float u = (e - 0.75f) / 0.25f;
                    pos = Vector3.Lerp(end + lift, end, u * u);   // 마지막엔 툭 내려앉는다
                }
                f.t.SetPositionAndRotation(pos, Quaternion.Slerp(r0, target.rotation, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, e * 1.3f))));
                f.t.localScale = Vector3.one * Mathf.Lerp(s0, target.lossyScale.x, e);
                yield return null;
            }
            Sound.PlayAt(SoundIds.Land, target.position);
            done();
        }

        IEnumerator FlyAway(Floater f, System.Action done)
        {
            f.flying = true;
            Vector3 p0 = f.t.position;
            float s0 = f.t.localScale.x;
            float t = 0f;
            while (t < 1f)
            {
                if (f.t == null) { done(); yield break; }
                t = Mathf.Min(1f, t + Time.deltaTime / arrivalDuration);
                f.t.position = p0 + Vector3.up * (4f * t * t);
                f.t.localScale = Vector3.one * Mathf.Lerp(s0, 0f, t);
                yield return null;
            }
            done();
        }

        float EstimateSquareSize()
        {
            BoardCell a = null, b = null;
            foreach (Transform child in boardView.transform)
            {
                if (!child.name.StartsWith("Square_")) continue;
                var cell = child.GetComponent<BoardCell>();
                if (cell == null) continue;
                if (cell.X == 0 && cell.Y == 0) a = cell;
                if (cell.X == 1 && cell.Y == 0) b = cell;
            }
            return a != null && b != null ? Vector3.Distance(a.transform.position, b.transform.position) : 1f;
        }

        void Finish()
        {
            hideReal = false;
            ShowRealPieces();
            if (root != null) Destroy(root.gameObject);
            root = null;
            floaters.Clear();
            IsArriving = false;
        }
    }
}
