using UnityEngine;
using WizardChess.Audio;

namespace WizardChess.Player
{
    /// <summary>
    /// 룩의 활 시위. 평소에는 활 끝 두 점 사이에 곧게, 왼손 그립으로 당기는 동안에는 왼손을 따라 당겨진다.
    /// 화살은 없고 놓으면 빛줄기가 날아간다(기획 #5).
    /// </summary>
    public class BowString : MonoBehaviour
    {
        public Transform top, bottom;
        public SwingGestureDetector detector;

        LineRenderer line;

        void Start()
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.positionCount = 3;
            line.widthMultiplier = 0.004f;
            line.useWorldSpace = true;
            line.sharedMaterial = MarkerMeshes.CreateMaterial(new Color(0.95f, 0.92f, 0.8f, 0.9f), 3000);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            if (line == null || top == null || bottom == null) return;
            Vector3 a = top.position, c = bottom.position;
            Vector3 nock = (a + c) * 0.5f;
            if (detector != null && detector.IsDrawing && detector.LeftHand != null)
            {
                // 왼손이 너무 멀면(조작 실수) 시위가 끝없이 늘어나지 않게 제한
                Vector3 pull = detector.LeftHand.position - nock;
                nock += Vector3.ClampMagnitude(pull, 0.7f);
            }
            line.SetPosition(0, a);
            line.SetPosition(1, nock);
            line.SetPosition(2, c);
        }

        /// <summary>시위를 놓을 때 활에서 과녁까지 빛줄기를 날린다 (약 0.2초).</summary>
        public static void FireBeam(Vector3 from, Vector3 to)
        {
            GameSound.PlayAt(SoundId.BowShot, from);   // FX-05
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
    }
}
