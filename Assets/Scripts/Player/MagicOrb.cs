using UnityEngine;
using WizardChess.Audio;

namespace WizardChess.Player
{
    /// <summary>
    /// 비숍의 빛 구체 (사용자 결정 12-10): 지팡이 끝에서 나가 잡힐 기물 주위를 두 바퀴 돌다가 가운데로 내리꽂힌다.
    /// </summary>
    /// <remarks>
    /// 쓰는 쪽은 <see cref="Done"/>이 될 때까지 기다렸다가 기물을 부순다. <see cref="HitDirection"/> = 내리꽂힌 방향(조각이 쓸려 갈 방향).
    /// 빛은 점광원 하나(범위 짧게, 1.5초 남짓)라 Quest 부담이 적다. 눈부신 섬광은 쓰지 않는다(기획 #10).
    /// </remarks>
    public class MagicOrb : MonoBehaviour
    {
        const float LaunchSeconds = 0.45f, OrbitSeconds = 1.3f, DiveSeconds = 0.15f, Turns = 2f;

        public bool Done { get; private set; }
        public Vector3 HitDirection { get; private set; } = Vector3.forward;

        Vector3 from, center;
        float radius, low, high, entryAngle, t, scale;
        Vector3 diveFrom;
        int phase;   // 0 날아감, 1 돎, 2 내리꽂힘, 3 끝(꼬리 사라지는 중)
        GameObject core;
        Light glow;
        Color color;

        /// <summary>구체를 띄운다.</summary>
        /// <param name="from">지팡이 끝</param>
        /// <param name="target">잡힐 기물의 렌더러 범위 (가운데·크기)</param>
        /// <param name="color">진영 색 (백 금색, 흑 시안)</param>
        /// <param name="sizeScale">칸 크기 배율 (사람 크기 기물 = 1)</param>
        public static MagicOrb Launch(Vector3 from, Bounds target, Color color, float sizeScale)
        {
            var go = new GameObject("BishopOrb");
            var orb = go.AddComponent<MagicOrb>();
            orb.Init(from, target, color, Mathf.Max(0.2f, sizeScale));
            return orb;
        }

        void Init(Vector3 start, Bounds target, Color c, float s)
        {
            from = start;
            center = target.center;
            scale = s;
            color = c;
            radius = Mathf.Max(0.35f * s, Mathf.Max(target.extents.x, target.extents.z) * 1.5f);
            low = center.y - target.extents.y * 0.3f;
            high = center.y + target.extents.y * 0.35f;
            Vector3 toFrom = from - center; toFrom.y = 0f;
            if (toFrom.sqrMagnitude < 1e-4f) toFrom = Vector3.forward;
            entryAngle = Mathf.Atan2(toFrom.z, toFrom.x);
            transform.position = from;

            // 빛나는 알맹이 + 흐린 겉빛
            core = Sphere("Core", 0.12f * s, new Color(Mathf.Lerp(c.r, 1f, 0.6f), Mathf.Lerp(c.g, 1f, 0.6f), Mathf.Lerp(c.b, 1f, 0.6f), 1f), 3060);
            Sphere("Halo", 0.27f * s, new Color(c.r, c.g, c.b, 0.35f), 3055).transform.SetParent(core.transform, true);

            glow = gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = c;
            glow.range = 1.6f * s;
            glow.intensity = 2.5f;
            glow.shadows = LightShadows.None;

            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.startWidth = 0.1f * s;
            trail.endWidth = 0f;
            trail.sharedMaterial = MarkerMeshes.CreateMaterial(new Color(c.r, c.g, c.b, 0.6f), 3050);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.minVertexDistance = 0.02f * s;

            Sound.PlayAt(SoundIds.Swing, from);   // FX-02: 지팡이를 크게 돌려 날려 보냄
        }

        GameObject Sphere(string name, float size, Color c, int queue)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.layer = 2;   // Ignore Raycast
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = MarkerMeshes.CreateMaterial(c, queue);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        Vector3 OrbitPoint(float k)   // k: 0 → 1 (두 바퀴)
        {
            float a = entryAngle + k * Turns * Mathf.PI * 2f;
            float r = radius * Mathf.Lerp(1f, 0.75f, k);
            return new Vector3(center.x + Mathf.Cos(a) * r, Mathf.Lerp(low, high, k), center.z + Mathf.Sin(a) * r);
        }

        void Update()
        {
            t += Time.deltaTime;
            switch (phase)
            {
                case 0:
                {
                    // 지팡이 끝 → 궤도 들어가는 점, 살짝 위로 휘어서
                    float k = Mathf.Clamp01(t / LaunchSeconds);
                    Vector3 entry = OrbitPoint(0f);
                    Vector3 p = Vector3.Lerp(from, entry, Mathf.SmoothStep(0f, 1f, k));
                    p.y += Mathf.Sin(k * Mathf.PI) * 0.25f * scale;
                    transform.position = p;
                    if (k >= 1f) { phase = 1; t = 0f; }
                    break;
                }
                case 1:
                {
                    // 두 바퀴: 처음엔 천천히, 점점 빠르게 (가속)
                    float k = Mathf.Clamp01(t / OrbitSeconds);
                    transform.position = OrbitPoint(k * k * 0.6f + k * 0.4f);
                    glow.intensity = Mathf.Lerp(2.5f, 4f, k);
                    if (k >= 1f) { phase = 2; t = 0f; diveFrom = transform.position; }
                    break;
                }
                case 2:
                {
                    float k = Mathf.Clamp01(t / DiveSeconds);
                    transform.position = Vector3.Lerp(diveFrom, center, k * k);
                    if (k >= 1f) Hit();
                    break;
                }
                default:
                    glow.intensity = Mathf.MoveTowards(glow.intensity, 0f, Time.deltaTime * 12f);
                    if (t > 0.4f) Destroy(gameObject);
                    break;
            }
        }

        void Hit()
        {
            Vector3 d = center - diveFrom; d.y = 0f;
            HitDirection = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            Done = true;
            phase = 3; t = 0f;
            if (core != null) core.SetActive(false);   // 꼬리와 빛만 잠깐 남았다 사라진다
        }

        /// <summary>건너뛰기: 바로 맞힌 것으로</summary>
        public void Finish()
        {
            if (Done) return;
            diveFrom = transform.position;
            transform.position = center;
            Hit();
        }
    }
}
