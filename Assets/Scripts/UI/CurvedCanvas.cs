using UnityEngine;
using UnityEngine.UI;

namespace WizardChess.UI
{
    /// <summary>
    /// 월드 공간 캔버스를 보는 사람 쪽으로 오목하게 휜 원통 면처럼 보이게 한다. 휘는 계산과 레이 교차를 맡는다.
    /// </summary>
    /// <remarks>
    /// <para>캔버스 자체는 평평하게 두고, 그림은 CurvedMeshEffect(이미지)와 CurvedTextEffect(TMP 글자)가 정점을 휘어 그린다.
    /// 클릭은 CurvedUIRaycaster가 레이를 원통 면과 교차시킨 뒤 평평한 좌표로 되돌려 찾는다. 그래서 보이는 곳과 눌리는 곳이 같다.</para>
    /// <para>좌표는 모두 캔버스 루트의 로컬 좌표(= 캔버스 픽셀)다. 원통의 축은 로컬 Y와 나란하고,
    /// 중심은 패널 가운데에서 보는 사람 쪽(-Z)으로 반지름만큼 떨어져 있다. 가장자리가 보는 사람 쪽으로 다가온다.</para>
    /// </remarks>
    [RequireComponent(typeof(Canvas))]
    public class CurvedCanvas : MonoBehaviour
    {
        [Tooltip("원통 반지름 (캔버스 픽셀). 작을수록 많이 휜다")]
        [SerializeField] float radius = 1400f;
        [Tooltip("넓은 이미지를 이 폭(픽셀)보다 잘게 나눠 휜다. 작을수록 매끄럽지만 정점이 늘어난다")]
        [SerializeField] float maxSegment = 24f;

        public float MaxSegment => maxSegment;

        public float Radius
        {
            get => radius;
            set
            {
                radius = Mathf.Max(1f, value);
                SetAllDirty();
            }
        }

        RectTransform root;
        public RectTransform Root => root != null ? root : root = (RectTransform)transform;

        /// <summary>평평한 루트 로컬 좌표 → 휜 루트 로컬 좌표. z는 면에서의 깊이(+Z가 보는 사람에게서 멀어지는 쪽).</summary>
        public Vector3 Bend(Vector3 flat)
        {
            float theta = flat.x / radius;
            float r = radius + flat.z;
            return new Vector3(r * Mathf.Sin(theta), flat.y, r * Mathf.Cos(theta) - radius);
        }

        /// <summary>휜 루트 로컬 좌표 → 평평한 루트 로컬 좌표. Bend의 역.</summary>
        public Vector3 Unbend(Vector3 curved)
        {
            float cz = curved.z + radius;
            float theta = Mathf.Atan2(curved.x, cz);
            float r = Mathf.Sqrt(curved.x * curved.x + cz * cz);
            return new Vector3(theta * radius, curved.y, r - radius);
        }

        /// <summary>
        /// 월드 레이와 휜 패널 면(z = 0)의 가장 가까운 교차점.
        /// </summary>
        /// <param name="worldRay">방향은 정규화돼 있어야 한다</param>
        /// <param name="maxDistance">월드 거리 한계</param>
        /// <param name="worldHit">보이는(휜) 면 위의 교차점</param>
        /// <param name="flatWorld">같은 점을 평평한 캔버스로 되돌린 위치. 그래픽 사각형 판정에 쓴다</param>
        /// <param name="distance">레이 시작점에서 교차점까지 월드 거리</param>
        /// <param name="worldNormal">교차점에서 보는 사람 쪽을 향하는 면 법선</param>
        public bool Intersect(Ray worldRay, float maxDistance, out Vector3 worldHit, out Vector3 flatWorld,
                              out float distance, out Vector3 worldNormal)
        {
            worldHit = flatWorld = worldNormal = Vector3.zero;
            distance = 0f;

            Transform t = transform;
            // InverseTransformVector는 스케일도 되돌리므로, 로컬 매개변수 s가 곧 월드 거리다
            Vector3 o = t.InverseTransformPoint(worldRay.origin);
            Vector3 d = t.InverseTransformVector(worldRay.direction);

            // XZ 평면에서 중심 (0, -R)인 원과의 교차: (ox + s dx)^2 + (oz + R + s dz)^2 = R^2
            float oz = o.z + radius;
            float a = d.x * d.x + d.z * d.z;
            if (a < 1e-12f) return false;   // 축과 나란한 레이
            float b = 2f * (o.x * d.x + oz * d.z);
            float c = o.x * o.x + oz * oz - radius * radius;
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return false;
            float sq = Mathf.Sqrt(disc);
            float s1 = (-b - sq) / (2f * a), s2 = (-b + sq) / (2f * a);

            Rect rect = Root.rect;
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? s1 : s2;
                if (s < 0f || s > maxDistance) continue;
                Vector3 p = o + d * s;
                float pz = p.z + radius;
                if (pz <= 0f) continue;   // 원통 뒤쪽 반은 패널이 아님
                float theta = Mathf.Atan2(p.x, pz);
                var flat = new Vector3(theta * radius, p.y, 0f);
                if (flat.x < rect.xMin || flat.x > rect.xMax || flat.y < rect.yMin || flat.y > rect.yMax) continue;

                worldHit = t.TransformPoint(p);
                flatWorld = t.TransformPoint(flat);
                distance = s;
                worldNormal = t.TransformDirection(new Vector3(-Mathf.Sin(theta), 0f, -Mathf.Cos(theta))).normalized;
                return true;
            }
            return false;
        }

        /// <summary>반지름을 바꾼 뒤 모든 그래픽을 다시 휘게 한다.</summary>
        public void SetAllDirty()
        {
            foreach (var g in GetComponentsInChildren<Graphic>(true)) g.SetVerticesDirty();
            foreach (var text in GetComponentsInChildren<TMPro.TMP_Text>(true)) text.havePropertiesChanged = true;
        }
    }
}
