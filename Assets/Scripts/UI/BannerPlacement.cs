using System.Collections;
using UnityEngine;
using WizardChess.Environment;

namespace WizardChess.UI
{
    /// <summary>
    /// 공중에 뜬 배너(차례 표시 스크롤)가 던전 홀의 기둥·천장에 가리지 않게 자리를 고친다.
    /// </summary>
    /// <remarks>
    /// <para>홀은 플레이 영역 + 보드 크기에 맞춰 지어져서 방마다 크기가 다르다(DungeonHall.ClearHalfSize = 기둥·벽이 없는 영역의 반폭).
    /// 배너가 그 영역 바깥(기둥 줄 너머)에 있으면 플레이어 눈에서 배너로 가는 선을 따라 영역 안쪽으로 당기고, 당긴 비율만큼 작게 한다.
    /// 그래서 플레이어에게는 같은 자리·같은 크기로 보이면서 기둥보다 앞에 온다. 위끝이 천장에 닿으면 내린다. 이미 안쪽이면 그대로 둔다.</para>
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

        bool fitted;

        // Start가 아니라 OnEnable: 대기 공간(타이틀)이 배너를 잠시 끄면 기다리던 코루틴이 죽는다. 다시 켜질 때 이어서 맞춘다
        void OnEnable()
        {
            if (!fitted) StartCoroutine(FitWhenReady());
        }

        IEnumerator FitWhenReady()
        {
            DungeonHall hall = null;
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
            Fit(hall);
        }

        void Fit(DungeonHall hall)
        {
            Transform h = hall.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(h.forward, Vector3.up).normalized;
            Vector3 pos = transform.position;
            Vector3 before = pos;

            // ① 앞뒤: 홀 가운데에서 배너까지 거리가 빈 영역 반폭 - 여백을 넘으면 눈 쪽으로 당기고 그만큼 줄인다
            //    (눈에서 본 방향·크기는 그대로, 기둥 줄보다 앞으로)
            float limit = hall.ClearHalfSize - wallMargin;
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : h.position + Vector3.up * 1.6f;
            float depth = Vector3.Dot(pos - h.position, fwd);
            float eyeDepth = Vector3.Dot(eye - h.position, fwd);
            if (Mathf.Abs(depth) > limit && Mathf.Abs(depth - eyeDepth) > 0.01f)
            {
                float target = Mathf.Sign(depth) * limit;
                float k = Mathf.Clamp((target - eyeDepth) / (depth - eyeDepth), 0.2f, 1f);
                pos = eye + (pos - eye) * k;
                transform.localScale *= k;
            }

            // ② 높이: 배너(글자+스크롤) 위끝이 천장 아래로
            Bounds b = Bounds();
            float top = b.max.y + (pos.y - before.y);
            float ceiling = h.position.y + ceilingHeight - ceilingMargin;
            if (b.size.y > 0f && top > ceiling) pos.y -= top - ceiling;

            if ((pos - before).sqrMagnitude > 1e-4f)
            {
                transform.position = pos;
                Debug.Log("[WizardChess UI] 배너를 홀 기둥·천장에 가리지 않게 옮김: " + before.ToString("F1") + " → " + pos.ToString("F1"));
            }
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
