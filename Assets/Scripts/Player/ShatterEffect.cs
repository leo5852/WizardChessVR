using UnityEngine;
using WizardChess.Audio;

namespace WizardChess.Player
{
    /// <summary>부서지는 모양 (기획 #5 "부서지는 모습")</summary>
    public enum ShatterStyle
    {
        /// <summary>킹: 위에서 내리는 빛을 맞고 부서진다</summary>
        LightFromAbove,
        /// <summary>퀸: 벤 자리를 따라 둘로 갈라진다</summary>
        SplitInTwo,
        /// <summary>룩: 빛줄기에 맞아 뒤로 무너진다</summary>
        CollapseBack,
        /// <summary>비숍: 휘두른 방향으로 쓸려 흩어진다</summary>
        SweptAway,
        /// <summary>나이트: 뒤로 튕겨 나가며 부서진다</summary>
        KnockedBack,
        /// <summary>폰 자동 공격, 상대의 공격</summary>
        Plain,
    }

    /// <summary>
    /// 잡힌 기물이 돌 조각으로 부서져 바닥에 흩어졌다가 사라진다 (약 1.5초).
    /// </summary>
    /// <remarks>
    /// <para>조각은 플레이어 쪽으로 날아오지 않게 한다(기획 #10 "부서진 조각이 얼굴로 날아오지 않게").
    /// 화면을 흔들거나 하얗게 번쩍이지 않는다.</para>
    /// <para>프레임이 모자라면 조각 수(<see cref="FragmentCount"/>)부터 줄인다(기획 #10 줄이는 순서).</para>
    /// </remarks>
    public static class ShatterEffect
    {
        /// <summary>조각 수. Quest에서 무거우면 줄인다.</summary>
        public static int FragmentCount = 14;
        const float Life = 1.5f;

        /// <param name="victim">부술 기물(대역). 이 함수가 지운다.</param>
        /// <param name="away">플레이어에게서 멀어지는 방향 (수평)</param>
        /// <param name="swing">휘두른 방향 (월드). 퀸·비숍에 쓴다</param>
        public static void Spawn(GameObject victim, Vector3 away, Vector3 swing, ShatterStyle style)
        {
            if (victim == null) return;
            var renderers = victim.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Object.Destroy(victim); return; }

            Bounds b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            Material mat = renderers[0].sharedMaterial;
            Color tint = renderers[0].material.HasProperty("_BaseColor") ? renderers[0].material.GetColor("_BaseColor") : Color.gray;
            Object.Destroy(victim);
            Sound.PlayAt(SoundIds.Shatter, b.center);   // FX-03

            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, away);
            float size = Mathf.Max(0.02f, Mathf.Min(b.size.x, b.size.z) * 0.3f);

            if (style == ShatterStyle.LightFromAbove) SpawnLightBeam(b);

            for (int i = 0; i < FragmentCount; i++)
            {
                Vector3 p = new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), Random.Range(b.min.z, b.max.z));
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Shard";
                go.layer = 2;   // Ignore Raycast: 포인터가 조각에 걸리지 않게
                go.transform.SetPositionAndRotation(p, Random.rotation);
                go.transform.localScale = Vector3.one * size * Random.Range(0.6f, 1.2f);
                var r = go.GetComponent<Renderer>();
                if (mat != null) r.sharedMaterial = mat;
                r.material.color = tint * Random.Range(0.8f, 1.05f);
                // 기물 재질의 룬 발광 맵이 큐브 조각에 얼룩처럼 찍히지 않게 조각은 발광을 끈다 (돌 조각처럼)
                r.material.DisableKeyword("_EMISSION");
                if (r.material.HasProperty("_EmissionColor")) r.material.SetColor("_EmissionColor", Color.black);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.05f;
                rb.AddForce(Impulse(style, p, b, away, side, swing), ForceMode.VelocityChange);
                rb.AddTorque(Random.insideUnitSphere * 8f, ForceMode.VelocityChange);
                go.AddComponent<ShardLife>().life = Life * Random.Range(0.8f, 1f);
            }
        }

        static Vector3 Impulse(ShatterStyle style, Vector3 p, Bounds b, Vector3 away, Vector3 side, Vector3 swing)
        {
            Vector3 jitter = Random.insideUnitSphere * 0.3f;
            Vector3 v;
            switch (style)
            {
                case ShatterStyle.LightFromAbove:
                    v = Vector3.down * 1.2f + RadialFlat(p, b) * 0.8f; break;
                case ShatterStyle.SplitInTwo:
                    // 벤 선(중앙 높이) 위쪽 조각은 휘두른 방향으로, 아래쪽은 그 자리에 무너짐
                    v = p.y > b.center.y ? Flat(swing) * 1.6f + Vector3.up * 0.3f : RadialFlat(p, b) * 0.4f; break;
                case ShatterStyle.CollapseBack:
                    v = away * 1.4f + Vector3.down * 0.5f; break;
                case ShatterStyle.SweptAway:
                    v = swing.normalized * 2f; break;
                case ShatterStyle.KnockedBack:
                    v = away * 2.2f + Vector3.up * 1f; break;
                default:
                    v = away * 1.2f + Vector3.up * 0.6f; break;
            }
            v += jitter;
            // 플레이어 쪽(= -away)으로는 날아가지 않게 막는다
            float toward = Vector3.Dot(v, -away);
            if (toward > 0f) v += away * toward;
            return v;
        }

        static Vector3 RadialFlat(Vector3 p, Bounds b) => Flat(p - b.center);

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.zero;
        }

        /// <summary>킹: 위에서 내리는 가는 빛 (짧고 부드럽게, 화면 전체가 하얘지지 않게)</summary>
        static void SpawnLightBeam(Bounds b)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "KingLight";
            Object.Destroy(go.GetComponent<Collider>());
            float h = 2.5f;
            go.transform.position = new Vector3(b.center.x, b.min.y + h * 0.5f, b.center.z);
            go.transform.localScale = new Vector3(b.size.x * 0.6f, h * 0.5f, b.size.z * 0.6f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = MarkerMeshes.CreateMaterial(new Color(1f, 0.95f, 0.7f, 0.35f), 3050);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<ShardLife>().life = 0.5f;
        }

        /// <summary>조각 수명: 마지막 40% 동안 작아지다 사라진다.</summary>
        class ShardLife : MonoBehaviour
        {
            public float life = 1.5f;
            float t;
            Vector3 startScale;

            void Start() { startScale = transform.localScale; }

            void Update()
            {
                t += Time.deltaTime;
                float k = t / life;
                if (k > 0.6f) transform.localScale = startScale * Mathf.Clamp01(1f - (k - 0.6f) / 0.4f);
                if (t >= life) Destroy(gameObject);
            }
        }
    }
}
