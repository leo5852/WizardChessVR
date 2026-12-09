using UnityEngine;
using WizardChess.Audio;

namespace WizardChess.Player
{
    /// <summary>
    /// 룩의 활 시위. 평소에는 활 끝 두 점 사이에 곧게, 왼손 그립으로 당기는 동안에는 왼손을 따라 당겨진다.
    /// 당기는 동안 시위에 화살이 걸려 보이고(사용자 결정 12-10), 놓으면 화살이 빛줄기를 끌며 날아간다(기획 #5 빛줄기).
    /// </summary>
    /// <remarks>
    /// 상대 룩의 공격 연출처럼 손이 없을 때는 <see cref="scriptedPull"/>(m)로 활 뒤쪽으로 당긴다.
    /// 화살 프리팹은 원점이 시위에 거는 끝(오늬), 촉이 +Z (WeaponLibrary.whiteArrow·blackArrow).
    /// </remarks>
    public class BowString : MonoBehaviour
    {
        public Transform top, bottom;
        public SwingGestureDetector detector;
        [Tooltip("당기는 동안 시위에 걸어 보여 줄 화살. 비우면 화살 없이 시위만")]
        public GameObject arrowPrefab;
        [Tooltip("손 없이 당길 때(상대 룩 연출) 활 뒤쪽으로 당긴 거리 (m, 활 크기 기준). 0이면 안 당김")]
        public float scriptedPull;

        LineRenderer line;
        GameObject arrow;

        /// <summary>시위에 걸린 화살 (당기는 중이 아니면 null)</summary>
        public Transform NockedArrow => arrow != null && arrow.activeSelf ? arrow.transform : null;

        void Start()
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.positionCount = 3;
            line.widthMultiplier = 0.004f * Mathf.Max(0.2f, transform.lossyScale.x);
            line.useWorldSpace = true;
            line.sharedMaterial = MarkerMeshes.CreateMaterial(new Color(0.95f, 0.92f, 0.8f, 0.9f), 3000);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            if (line == null || top == null || bottom == null) return;
            Vector3 a = top.position, c = bottom.position;
            Vector3 rest = (a + c) * 0.5f, nock = rest;
            bool pulling = false;
            if (detector != null && detector.IsDrawing && detector.LeftHand != null)
            {
                // 왼손이 너무 멀면(조작 실수) 시위가 끝없이 늘어나지 않게 제한
                Vector3 pull = detector.LeftHand.position - rest;
                nock += Vector3.ClampMagnitude(pull, 0.7f);
                pulling = true;
            }
            else if (scriptedPull > 0.001f)
            {
                nock -= transform.forward * scriptedPull * transform.lossyScale.z;
                pulling = true;
            }
            line.SetPosition(0, a);
            line.SetPosition(1, nock);
            line.SetPosition(2, c);
            UpdateArrow(pulling, nock);
        }

        /// <summary>당기는 동안 시위 가운데에 화살을 건다. 화살은 활 손잡이(원점 조금 앞)를 향한다</summary>
        void UpdateArrow(bool pulling, Vector3 nock)
        {
            if (!pulling || arrowPrefab == null)
            {
                if (arrow != null) arrow.SetActive(false);
                return;
            }
            if (arrow == null)
            {
                arrow = Instantiate(arrowPrefab, transform);
                arrow.name = "NockedArrow";
                foreach (var col in arrow.GetComponentsInChildren<Collider>(true)) Destroy(col);
                arrow.transform.localScale = Vector3.one;   // 활과 같은 배율 (상대 룩은 칸 크기에 맞춰 줄어 있다)
            }
            arrow.SetActive(true);
            Vector3 rest = transform.position + transform.forward * (0.05f * transform.lossyScale.z);
            Vector3 dir = rest - nock;
            if (dir.sqrMagnitude < 1e-6f) dir = transform.forward;
            arrow.transform.SetPositionAndRotation(nock, Quaternion.LookRotation(dir, transform.up));
        }

        void OnDestroy()
        {
            if (arrow != null) Destroy(arrow);
        }

        /// <summary>
        /// 화살을 쏜다: 걸려 있던 화살(없으면 arrowPrefab 새로)이 빛줄기를 끌며 과녁까지 날아간다 (약 0.2초).
        /// arrowPrefab이 없으면 예전처럼 빛줄기만.
        /// </summary>
        public static void FireArrow(BowString bow, Vector3 from, Vector3 to)
        {
            GameObject prefab = bow != null ? bow.arrowPrefab : null;
            float scale = bow != null ? bow.transform.lossyScale.x : 1f;
            if (bow != null && bow.NockedArrow != null) from = bow.NockedArrow.position;
            FireBeam(from, to);
            if (bow != null) { bow.scriptedPull = 0f; if (bow.arrow != null) bow.arrow.SetActive(false); }
            if (prefab == null) return;

            var flying = Instantiate(prefab);
            flying.name = "FlyingArrow";
            foreach (var col in flying.GetComponentsInChildren<Collider>(true)) Destroy(col);
            flying.transform.localScale = Vector3.one * scale;
            // 화살 원점은 오늬. 촉이 과녁 가운데에 닿을 때 끝나도록 화살 길이만큼 덜 간다
            float length = 0.4f * scale;
            Vector3 dir = (to - from).normalized;
            flying.AddComponent<Flight>().Init(from, to - dir * length, Quaternion.LookRotation(dir, Vector3.up), 0.2f);
        }

        /// <summary>시위를 놓을 때 활에서 과녁까지 빛줄기를 날린다 (약 0.2초).</summary>
        public static void FireBeam(Vector3 from, Vector3 to)
        {
            Sound.PlayAt(SoundIds.BowShoot, from);   // FX-05
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "RookBeam";
            Object.Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = MarkerMeshes.CreateMaterial(new Color(1f, 0.9f, 0.5f, 0.8f), 3050);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<Beam>().Init(from, to);
        }

        class Beam : MonoBehaviour
        {
            Vector3 from, to;
            float t;
            const float Duration = 0.2f, Length = 0.35f;

            public void Init(Vector3 a, Vector3 b)
            {
                from = a;
                to = b;
                transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
                transform.localScale = new Vector3(0.015f, Length * 0.5f, 0.015f);
                transform.position = a;
            }

            void Update()
            {
                t += Time.deltaTime / Duration;
                transform.position = Vector3.Lerp(from, to, Mathf.Clamp01(t));
                if (t >= 1f) Destroy(gameObject);
            }
        }

        /// <summary>날아가는 화살: from → to로 곧게, 도착하면 사라진다</summary>
        class Flight : MonoBehaviour
        {
            Vector3 from, to;
            float t, duration;

            public void Init(Vector3 a, Vector3 b, Quaternion rotation, float seconds)
            {
                from = a; to = b; duration = Mathf.Max(0.01f, seconds);
                transform.SetPositionAndRotation(a, rotation);
            }

            void Update()
            {
                t += Time.deltaTime / duration;
                transform.position = Vector3.Lerp(from, to, Mathf.Clamp01(t));
                if (t >= 1f) Destroy(gameObject);
            }
        }
    }
}
