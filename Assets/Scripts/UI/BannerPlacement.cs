using System.Collections;
using UnityEngine;
using WizardChess.Environment;
using WizardChess.Player;

namespace WizardChess.UI
{
    /// <summary>
    /// 공중에 뜬 배너(차례 표시 스크롤)를 상대 진영 위에 두고, 던전 홀의 기둥·천장에 가리지 않게 자리를 고친다.
    /// </summary>
    /// <remarks>
    /// <para>판이 깔릴 때마다(RoomBoardPlacer.PlaceInRoom) 배너를 판 가운데에서 상대 진영 쪽 끝 위로 옮겨 플레이어를 보게 한다.
    /// 판은 시작할 때 바라보던 방향으로 깔리므로, 뒤를 보고 시작해도(타이틀로 돌아가 다시 시작 등) 배너가 등 뒤에 남지 않는다.
    /// 블링크·순간이동으로 판이 미끄러지면 배너도 판과 함께 움직여, 늘 상대 진영 가운데 위(판 중심선)에 있다.</para>
    /// <para>홀은 플레이 영역 + 보드 크기에 맞춰 지어져서 방마다 크기가 다르다(DungeonHall.ClearHalfSize = 기둥·벽이 없는 영역의 반폭).
    /// 배너가 그 영역 바깥(기둥 줄 너머)에 있으면 플레이어 눈에서 배너로 가는 선을 따라 영역 안쪽으로 당기고, 당긴 비율만큼 작게 한다.
    /// 그래서 플레이어에게는 같은 자리·같은 크기로 보이면서 기둥보다 앞에 온다. 위끝이 천장에 닿으면 내린다. 이미 안쪽이면 그대로 둔다.
    /// 판이 홀과 다른 방향으로 깔리면 배너가 옆벽 쪽에 오므로 앞뒤·좌우를 모두 본다.</para>
    /// <para>BoardView가 차례 표시에 자동으로 붙인다. 값을 바꾸고 싶으면 씬의 차례 표시 글자(Text (TMP))에 이 컴포넌트를 직접 붙여 두면 그 값을 쓴다.</para>
    /// </remarks>
    public class BannerPlacement : MonoBehaviour
    {
        [Tooltip("기둥·벽이 없는 영역 끝에서 이만큼(m) 안쪽까지만 둔다")]
        public float wallMargin = 1f;
        [Tooltip("천장(홀 바닥에서 ceilingHeight m)에서 이만큼(m) 아래까지만 둔다")]
        public float ceilingMargin = 0.6f;
        public float ceilingHeight = 10f;
        [Tooltip("홀이 지어지기를 기다리는 최대 시간 (초)")]
        public float waitSeconds = 10f;

        [Header("판 따라가기")]
        [Tooltip("배너를 판에 붙여 늘 상대 진영 가운데 위에 둔다 (판이 깔리거나 순간이동으로 미끄러져도). 끄면 씬에 놓인 자리에 고정")]
        public bool followBoard = true;
        [Tooltip("판 가운데에서 상대 쪽으로 배너까지 거리 (칸 수). 기둥에 걸리면 자리 맞추기가 플레이어 쪽으로 당긴다")]
        public float distanceInSquares = 7.35f;
        [Tooltip("판 윗면에서 배너 가운데까지 높이 (칸 수)")]
        public float heightInSquares = 6.3f;

        bool fitted;
        DungeonHall hall;
        RoomBoardPlacer placer;
        int anchoredPlaceCount = -1;
        Vector3 baseScale;
        // 자리 맞추기를 마친 배너의 판 기준 자리: 판 가운데에서 상대 쪽으로 along(m), 위로 height(m). 좌우는 늘 판 가운데
        bool hasBoardOffset;
        float along, height;

        void Awake()
        {
            baseScale = transform.localScale;
        }

        // Start가 아니라 OnEnable: 대기 공간(타이틀)이 배너를 잠시 끄면 기다리던 코루틴이 죽는다. 다시 켜질 때 이어서 맞춘다
        void OnEnable()
        {
            if (!fitted) StartCoroutine(FitWhenReady());
        }

        // 판이 다시 깔렸으면(새 대국·타이틀에서 다시 시작) 배너도 그 방향으로 다시 놓는다.
        // 그 밖에는 블링크·순간이동으로 판이 미끄러져도 판 기준 같은 자리(상대 진영 가운데 위)를 지킨다
        void LateUpdate()
        {
            if (!fitted || !followBoard) return;
            if (placer == null) placer = FindAnyObjectByType<RoomBoardPlacer>();
            if (placer == null || !placer.IsPlaced) return;
            if (placer.PlaceCount != anchoredPlaceCount) Place();
            else FollowBoard();
        }

        // 판 가운데·상대 쪽 방향 (월드). 판이 아직 없으면 false
        bool BoardFrame(out Vector3 center, out Vector3 toward, out float square)
        {
            center = toward = Vector3.zero;
            square = 0f;
            if (placer == null || !placer.IsPlaced) return false;
            BoardGeometry g = placer.Geometry;
            if (!g.IsValid) return false;
            center = g.Board.TransformPoint(new Vector3(0f, g.SquareTopLocal(0, 0).y, 0f));
            toward = Vector3.ProjectOnPlane(placer.TowardOpponent, Vector3.up);
            if (toward.sqrMagnitude < 1e-4f) return false;
            toward.Normalize();
            square = g.SquareSizeWorld;
            return true;
        }

        void FollowBoard()
        {
            if (!hasBoardOffset || !BoardFrame(out Vector3 center, out Vector3 toward, out _)) return;
            Vector3 pos = center + toward * along + Vector3.up * height;
            if ((pos - transform.position).sqrMagnitude > 1e-6f) transform.position = pos;
        }

        IEnumerator FitWhenReady()
        {
            for (float t = 0f; t < waitSeconds; t += Time.unscaledDeltaTime)
            {
                if (hall == null) hall = FindAnyObjectByType<DungeonHall>();
                if (hall != null && hall.IsBuilt) break;
                yield return null;
            }
            if (hall == null || !hall.IsBuilt) yield break;   // 홀이 없으면(서브모듈 없음 등) 그대로
            yield return null;                                 // 스크롤이 글자 크기에 맞춰진 뒤
            yield return null;
            fitted = true;
            Place();
        }

        void Place()
        {
            transform.localScale = baseScale;   // 전에 자리 맞추기가 줄인 크기를 되돌리고 다시 맞춘다
            if (followBoard) AnchorToBoard();
            if (hall != null && hall.IsBuilt) Fit(hall);
            // 맞춘 자리를 판 기준으로 기억한다. 좌우는 버려서 늘 판(상대 진영) 가운데에 오게 한다
            if (followBoard && BoardFrame(out Vector3 center, out Vector3 toward, out _))
            {
                Vector3 d = transform.position - center;
                along = Vector3.Dot(d, toward);
                height = d.y;
                hasBoardOffset = true;
                FollowBoard();
            }
        }

        // 판 가운데 → 상대 진영 쪽으로 distanceInSquares칸, 판 위로 heightInSquares칸. 글자가 플레이어 쪽을 보게 돌린다
        void AnchorToBoard()
        {
            if (placer == null) placer = FindAnyObjectByType<RoomBoardPlacer>();
            if (placer == null || !placer.IsPlaced) return;
            anchoredPlaceCount = placer.PlaceCount;
            if (!BoardFrame(out Vector3 center, out Vector3 toward, out float square)) return;
            transform.SetPositionAndRotation(center + toward * (distanceInSquares * square) + Vector3.up * (heightInSquares * square),
                                             Quaternion.LookRotation(toward, Vector3.up));
        }

        void Fit(DungeonHall hall)
        {
            Transform h = hall.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(h.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 pos = transform.position;
            Vector3 before = pos;

            // ① 수평: 홀 가운데에서 배너까지 (앞뒤·좌우 각각) 빈 영역 반폭 - 여백을 넘으면 눈 쪽으로 당기고 그만큼 줄인다
            //    (눈에서 본 방향·크기는 그대로, 기둥 줄보다 앞으로)
            float limit = hall.ClearHalfSize - wallMargin;
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : h.position + Vector3.up * 1.6f;
            float k = 1f;
            foreach (Vector3 axis in new[] { fwd, right })
            {
                float d = Vector3.Dot(pos - h.position, axis);
                float e = Vector3.Dot(eye - h.position, axis);
                if (Mathf.Abs(d) <= limit || Mathf.Abs(d - e) <= 0.01f) continue;
                k = Mathf.Min(k, (Mathf.Sign(d) * limit - e) / (d - e));
            }
            k = Mathf.Clamp(k, 0.2f, 1f);
            if (k < 1f)
            {
                pos = eye + (pos - eye) * k;
                transform.localScale *= k;
            }

            // ② 높이: 배너(글자+스크롤) 위끝이 천장 아래로
            Bounds b = Bounds();
            float top = b.max.y + (pos.y - before.y);   // 크기는 이미 줄었고, 위치만 옮길 만큼 더한다
            float ceiling = h.position.y + ceilingHeight - ceilingMargin;
            if (b.size.y > 0f && top > ceiling) pos.y -= top - ceiling;

            transform.position = pos;
            Debug.Log("[WizardChess UI] 배너 자리: " + before.ToString("F1") + " → " + pos.ToString("F1") + " (크기 ×" + k.ToString("0.00") + ")");
        }

        Bounds Bounds()
        {
            var rs = GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
