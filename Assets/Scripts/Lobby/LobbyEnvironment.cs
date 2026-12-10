using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WizardChess.Environment;
using WizardChess.Player;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 대기 공간의 배경: 아주 어두운 공간에 체스판이 끝없이 이어진다(기획 #4 "체스보드 바닥이 끝없이 이어지는 곳").
    /// 홀 바닥은 처음부터 깔려 있고(가짜 판 아래), 대국을 시작하면 가짜 판들이 바닥 속으로 스며들어 사라지고 벽·기둥·천장이 솟아 지어지며 불이 밝아진다. 메인 판만 남는다.
    /// </summary>
    /// <remarks>
    /// <para>가짜 판은 메인 판 모델(BoardView가 만든 BoardModel)을 둘레에 겹겹이 복제한 것이다. 검은 안개로 멀어질수록 어둠에 묻혀 끝이 보이지 않는다.</para>
    /// <para>던전 홀(DungeonHall)은 대기 공간에서도 평소처럼 지어지지만, 다 지어지면 바닥만 남기고 바로 숨겨 둔다. 시작할 때 모듈마다 제자리에서 떨어진 곳(바닥은 아래, 천장은 위)에서
    /// 가운데부터 바깥 순서로 솟아 제자리에 맞춰진다. 횃불 빛은 0에서 원래 밝기로 올라간다.</para>
    /// <para>안개는 빌드에서 셰이더 변형이 빠지지 않아야 보인다. 메뉴 "WizardChess/타이틀: 대기 공간 연결"이 Graphics 설정의 Linear 안개만 남겨 둔다 (Exp·Exp2는 빼서 셰이더 변형을 줄인다).</para>
    /// </remarks>
    public class LobbyEnvironment : MonoBehaviour
    {
        [SerializeField] BoardView boardView;
        [SerializeField] DungeonHall hall;

        [Header("어두운 대기 공간")]
        [Tooltip("대기 공간의 주변광·반사 배율 (씬 원래 값에 곱한다. 시작하면 원래 값까지 이어서 밝아진다)")]
        [SerializeField] float lobbyAmbientScale = 0.18f;
        [Tooltip("검은 안개가 시작·끝나는 거리 (m). 끝 너머의 판은 완전히 어둠에 묻힌다")]
        [SerializeField] float fogStart = 5f;
        [SerializeField] float fogEnd = 32f;
        [Tooltip("대기 공간에서 다른 조명(보드 위 조명 등)의 밝기 배율")]
        [SerializeField] float otherLightScale = 0.35f;
        [Tooltip("메인 판 둘레에 까는 가짜 판의 겹 수 (3이면 7×7 - 1 = 48장)")]
        [SerializeField] int rings = 3;

        [Header("시작 연출")]
        [Tooltip("홀 바닥 밖의 가짜 판이 꺼지는 깊이 (m). 바닥 위의 판은 바닥 아래로 꼭 맞게만 내려간다")]
        [SerializeField] float sinkDepth = 6f;
        [Tooltip("가짜 판 하나가 바닥으로 스며드는 시간 (초)")]
        [SerializeField] float sinkDuration = 1.6f;
        [Tooltip("한 겹 바깥 판이 꺼지기 시작하는 간격 (초)")]
        [SerializeField] float sinkRingDelay = 0.2f;
        [Tooltip("던전 모듈이 떨어진 곳에서 솟는 거리 (m)")]
        [SerializeField] float buildDistance = 12f;
        [Tooltip("모듈 하나가 제자리에 오는 시간 (초)")]
        [SerializeField] float buildDuration = 0.9f;
        [Tooltip("가운데 모듈과 가장 바깥 모듈의 출발 차이 (초)")]
        [SerializeField] float buildSpread = 1.8f;
        [Tooltip("판이 꺼지기 시작하고 던전이 솟기 시작할 때까지 (초)")]
        [SerializeField] float buildDelay = 0.35f;
        [Tooltip("시작을 누르면 이 시간(초) 동안 완전히 어두워진다 (암전)")]
        [SerializeField] float blackoutDuration = 0.5f;
        [Tooltip("완전히 어두운 채로 머무는 시간 (초)")]
        [SerializeField] float blackoutHold = 0.6f;
        [Tooltip("암전 뒤 원래 밝기까지 서서히 켜지는 시간 (초)")]
        [SerializeField] float lightUpDuration = 3.5f;

        /// <summary>대기 공간에서 대국으로 넘어가는 연출 중</summary>
        public static bool IsTransitioning { get; private set; }

        struct SavedLighting
        {
            public AmbientMode ambientMode;
            public Color ambientSky, ambientEquator, ambientGround;
            public Material skybox;
            public float ambientIntensity, reflectionIntensity;
            public bool fog;
            public FogMode fogMode;
            public Color fogColor;
            public float fogStart, fogEnd, fogDensity;
            public CameraClearFlags clearFlags;
            public Color background;
        }

        class Module
        {
            public Transform t;
            public Vector3 rest, from;
            public float delay;
        }

        SavedLighting saved;
        bool inLobby, hallHidden;   // hallHidden: 바닥만 남기고 나머지 모듈을 꺼 둠
        Vector3 center;
        Camera cam;
        Transform fakeRoot;
        readonly List<Transform> fakeBoards = new List<Transform>();
        readonly List<(Light light, float intensity)> dimmed = new List<(Light, float)>();
        readonly List<Module> modules = new List<Module>();

        void Awake()
        {
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            if (hall == null) hall = FindAnyObjectByType<DungeonHall>();
        }

        void OnDisable()
        {
            // 연출 도중 꺼지면 원래 모습으로 바로 돌린다
            if (inLobby || IsTransitioning) RestoreImmediately();
        }

        // ───────────────────────── 대기 공간 ─────────────────────────

        /// <summary>어두운 대기 공간으로 바꾼다. center = 메인 판 가운데 (바닥 높이)</summary>
        public void EnterLobby(Vector3 boardCenter)
        {
            if (inLobby) return;
            inLobby = true;
            center = boardCenter;
            cam = Camera.main;

            saved = new SavedLighting
            {
                ambientMode = RenderSettings.ambientMode,
                ambientSky = RenderSettings.ambientSkyColor,
                ambientEquator = RenderSettings.ambientEquatorColor,
                ambientGround = RenderSettings.ambientGroundColor,
                ambientIntensity = RenderSettings.ambientIntensity,
                reflectionIntensity = RenderSettings.reflectionIntensity,
                fog = RenderSettings.fog,
                fogMode = RenderSettings.fogMode,
                fogColor = RenderSettings.fogColor,
                fogStart = RenderSettings.fogStartDistance,
                fogEnd = RenderSettings.fogEndDistance,
                fogDensity = RenderSettings.fogDensity,
                clearFlags = cam != null ? cam.clearFlags : CameraClearFlags.Skybox,
                background = cam != null ? cam.backgroundColor : Color.black,
            };

            // 주변광 방식(씬은 Trilight)은 그대로 두고 색만 어둡게: 시작할 때 같은 방식 안에서 원래 색까지 이어진다
            SetAmbient(0f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.black;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;   // 하늘 대신 검은 바탕
                cam.backgroundColor = Color.black;
            }

            dimmed.Clear();
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (hall != null && l.transform.IsChildOf(hall.transform)) continue;
                dimmed.Add((l, l.intensity));
                l.intensity *= otherLightScale;
            }

            BuildFakeBoards();
            HideHallIfBuilt();
        }

        void LateUpdate()
        {
            // 홀은 보드가 깔린 뒤에 지어진다. 지어지는 그 프레임에 숨겨 대기 공간에서는 보이지 않게
            if (inLobby && !hallHidden) HideHallIfBuilt();
        }

        void HideHallIfBuilt()
        {
            if (hall == null || !hall.IsBuilt || hallHidden) return;
            hallHidden = true;

            hall.TorchScale = 0f;   // 횃불은 TorchFlicker가 매 프레임 밝기를 정한다. 배율로 끈다

            // 모듈마다 제자리와 출발점: 바닥·벽은 아래에서, 천장(높은 곳)은 위에서. 가운데부터 바깥으로
            modules.Clear();
            float maxDist = 0.01f;
            var floor = new HashSet<Transform>(hall.FloorParts);
            foreach (Transform child in hall.transform)
            {
                if (floor.Contains(child)) continue;   // 바닥은 처음부터 깔려 있다 (가짜 판 아래)
                Vector3 rest = child.localPosition;
                maxDist = Mathf.Max(maxDist, new Vector2(rest.x, rest.z).magnitude);
                modules.Add(new Module { t = child, rest = rest });
            }
            foreach (var m in modules)
            {
                bool fromAbove = m.rest.y > 4.5f;
                m.from = m.rest + (fromAbove ? Vector3.up : Vector3.down) * buildDistance;
                float d = new Vector2(m.rest.x, m.rest.z).magnitude / maxDist;
                m.delay = d * buildSpread;
            }
            foreach (var m in modules) m.t.gameObject.SetActive(false);
        }

        /// <summary>메인 판 모델을 둘레에 겹겹이 복제한다. 판 모델의 실제 폭(테두리 포함)만큼 띄워 이어 붙인다.</summary>
        void BuildFakeBoards()
        {
            if (boardView == null) return;
            Transform model = boardView.transform.Find("BoardModel");
            if (model == null)
            {
                Debug.LogWarning("[WizardChess 대기 공간] 판 모델(BoardModel)이 없어 끝없는 판을 깔지 않습니다");
                return;
            }

            // 판 기준 좌표로 모델 크기를 잰다
            Transform board = boardView.transform;
            Bounds b = new Bounds();
            bool has = false;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                Bounds wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? wb.min.x : wb.max.x, (i & 2) == 0 ? wb.min.y : wb.max.y, (i & 4) == 0 ? wb.min.z : wb.max.z);
                    Vector3 p = board.InverseTransformPoint(corner);
                    if (!has) { b = new Bounds(p, Vector3.zero); has = true; } else b.Encapsulate(p);
                }
            }
            if (!has) return;
            Vector3 stepX = board.TransformVector(new Vector3(b.size.x, 0f, 0f));
            Vector3 stepZ = board.TransformVector(new Vector3(0f, 0f, b.size.z));

            var root = fakeRoot = new GameObject("LobbyEndlessBoards").transform;
            for (int ix = -rings; ix <= rings; ix++)
                for (int iz = -rings; iz <= rings; iz++)
                {
                    if (ix == 0 && iz == 0) continue;   // 가운데는 메인 판
                    var copy = Instantiate(model.gameObject, root);
                    copy.name = "FakeBoard_" + ix + "_" + iz;
                    copy.transform.SetPositionAndRotation(model.position + stepX * ix + stepZ * iz, model.rotation);
                    copy.transform.localScale = model.lossyScale;
                    foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
                    foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                    fakeBoards.Add(copy.transform);
                }
        }

        // ───────────────────────── 대국으로 ─────────────────────────

        /// <summary>가짜 판이 꺼지고 던전이 지어지며 불이 밝아진다. 대국 설정에서 시작을 누를 때 부른다.</summary>
        public void ExitLobby()
        {
            if (!inLobby) return;
            inLobby = false;
            IsTransitioning = true;
            StartCoroutine(Transition());
        }

        IEnumerator Transition()
        {
            // 가짜 판: 가까운 겹부터 차례로 바닥 아래로
            // 가짜 판: 메인 판 가까운 겹부터 차례로 바닥 속으로 스며든다.
            // 홀 바닥 위의 판은 윗면이 바닥 아래로 들어갈 만큼만, 바닥 밖의 판은 깊이 (곧 솟는 벽에 가려진다)
            Bounds floor = FloorBounds(out bool hasFloor);
            var sinkStart = new List<(Transform t, Vector3 from, float delay, float depth)>();
            float maxRing = 0.01f;
            foreach (var t in fakeBoards) if (t != null) maxRing = Mathf.Max(maxRing, HorizontalDistance(t.position));
            foreach (var t in fakeBoards)
            {
                if (t == null) continue;
                Bounds b = RendererBounds(t);
                bool onFloor = hasFloor && b.min.x >= floor.min.x - 0.01f && b.max.x <= floor.max.x + 0.01f
                                        && b.min.z >= floor.min.z - 0.01f && b.max.z <= floor.max.z + 0.01f;
                float depth = onFloor ? Mathf.Max(0.05f, b.max.y - floor.max.y + 0.05f) : sinkDepth;
                sinkStart.Add((t, t.position, HorizontalDistance(t.position) / maxRing * sinkRingDelay * rings, depth));
            }

            // 던전: 모듈을 출발점에 두고 켠다. 횃불은 꺼진 채로
            if (hall != null && hallHidden)
            {
                foreach (var m in modules)
                {
                    if (m.t == null) continue;
                    m.t.localPosition = m.from;
                    m.t.gameObject.SetActive(true);
                }
                hall.TorchScale = 0f;
            }

            float sinkEnd = sinkRingDelay * rings + sinkDuration;
            float buildEnd = buildDelay + buildSpread + buildDuration;
            float lightUpStart = blackoutDuration + blackoutHold;
            float total = Mathf.Max(Mathf.Max(sinkEnd, buildEnd), lightUpStart + lightUpDuration);
            // 하늘: 검은 바탕에서 하늘로 바꾸되 밝기 0에서 올린다 (문·틈으로 보이는 하늘이 한 번에 켜지지 않게).
            // 원본 재질은 건드리지 않게 복사본을 쓰고 끝나면 되돌린다
            saved.skybox = RenderSettings.skybox;
            Material sky = null;
            float skyExposure = 1f;
            if (saved.skybox != null && saved.skybox.HasProperty("_Exposure") && cam != null && saved.clearFlags == CameraClearFlags.Skybox)
            {
                sky = new Material(saved.skybox);
                skyExposure = sky.GetFloat("_Exposure");
                sky.SetFloat("_Exposure", 0f);
                RenderSettings.skybox = sky;
                cam.clearFlags = CameraClearFlags.Skybox;
            }

            for (float t = 0f; ; t += Time.deltaTime)
            {
                // 판 꺼짐
                foreach (var s in sinkStart)
                {
                    if (s.t == null) continue;
                    float u = Mathf.Clamp01((t - s.delay) / sinkDuration);
                    s.t.position = s.from + Vector3.down * (s.depth * Mathf.SmoothStep(0f, 1f, u));
                }

                // 던전 솟음: 마지막에 살짝 지나쳤다가 제자리 (덜컹 맞춰지는 느낌)
                foreach (var m in modules)
                {
                    if (m.t == null) continue;
                    float u = Mathf.Clamp01((t - buildDelay - m.delay) / buildDuration);
                    m.t.localPosition = Vector3.LerpUnclamped(m.from, m.rest, EaseOutBack(u));
                }

                // 불·주변광·안개: 던전이 지어지는 동안 서서히 밝아진다
                // 조명: 대기 공간 밝기 → 암전(0) → 머묾 → 서서히 원래 밝기 (처음엔 아주 느리게 밝아지는 곡선)
                float dark = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.01f, blackoutDuration)));
                float up = Mathf.Clamp01((t - lightUpStart) / Mathf.Max(0.01f, lightUpDuration));
                float light = up * up * (3f - 2f * up) * up;   // smoothstep × u: 켜지는 첫머리가 더 은은하게
                float lobbyLevel = t < lightUpStart ? 1f - dark : 0f;   // 대기 공간 조명이 남은 비율
                if (hall != null) hall.TorchScale = light;
                foreach (var (l, i) in dimmed) if (l != null) l.intensity = i * Mathf.Max(otherLightScale * lobbyLevel, light);
                SetAmbient(light, lobbyLevel);
                if (sky != null) sky.SetFloat("_Exposure", skyExposure * light);
                // 안개는 끝에서 아주 멀리 밀어 두어, 마지막에 꺼도 달라 보이지 않게
                float far = light * light;
                RenderSettings.fogStartDistance = Mathf.Lerp(fogStart, 1000f, far);
                RenderSettings.fogEndDistance = Mathf.Lerp(fogEnd, 2000f, far);

                if (t >= total) break;
                yield return null;
            }

            RestoreImmediately();
        }

        Bounds FloorBounds(out bool has)
        {
            has = false;
            var b = new Bounds();
            if (hall == null) return b;
            foreach (var part in hall.FloorParts)
            {
                if (part == null) continue;
                foreach (var r in part.GetComponentsInChildren<Renderer>())
                {
                    if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                }
            }
            return b;
        }

        static Bounds RendererBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>주변광·반사를 대기 공간 밝기(0)에서 씬 원래 밝기(1) 사이로</summary>
        /// <param name="k">원래 밝기 쪽 비율 (0~1)</param>
        /// <param name="lobbyLevel">대기 공간 밝기가 남은 비율 (1 = 대기 공간 그대로, 0 = 암전)</param>
        void SetAmbient(float k, float lobbyLevel = 1f)
        {
            float m = Mathf.Max(lobbyAmbientScale * lobbyLevel, k);
            RenderSettings.ambientSkyColor = saved.ambientSky * m;
            RenderSettings.ambientEquatorColor = saved.ambientEquator * m;
            RenderSettings.ambientGroundColor = saved.ambientGround * m;
            // Skybox 방식 주변광은 색 대신 세기로 어둡게
            RenderSettings.ambientIntensity = saved.ambientMode == AmbientMode.Skybox ? saved.ambientIntensity * m : saved.ambientIntensity;
            RenderSettings.reflectionIntensity = saved.reflectionIntensity * m;
        }

        float HorizontalDistance(Vector3 p)
        {
            Vector3 d = p - center;
            d.y = 0f;
            return d.magnitude;
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.2f, c3 = c1 + 1f;
            float a = x - 1f;
            return 1f + c3 * a * a * a + c1 * a * a;
        }

        /// <summary>원래 조명·하늘·홀로 바로 돌리고 가짜 판을 지운다</summary>
        void RestoreImmediately()
        {
            RenderSettings.ambientMode = saved.ambientMode;
            RenderSettings.ambientSkyColor = saved.ambientSky;
            RenderSettings.ambientEquatorColor = saved.ambientEquator;
            RenderSettings.ambientGroundColor = saved.ambientGround;
            if (saved.skybox != null && RenderSettings.skybox != saved.skybox)
            {
                var copy = RenderSettings.skybox;
                RenderSettings.skybox = saved.skybox;
                if (copy != null) Destroy(copy);
            }
            RenderSettings.ambientIntensity = saved.ambientIntensity;
            RenderSettings.reflectionIntensity = saved.reflectionIntensity;
            RenderSettings.fog = saved.fog;
            RenderSettings.fogMode = saved.fogMode;
            RenderSettings.fogColor = saved.fogColor;
            RenderSettings.fogStartDistance = saved.fogStart;
            RenderSettings.fogEndDistance = saved.fogEnd;
            RenderSettings.fogDensity = saved.fogDensity;
            if (cam != null)
            {
                cam.clearFlags = saved.clearFlags;
                cam.backgroundColor = saved.background;
            }

            foreach (var (l, i) in dimmed) if (l != null) l.intensity = i;
            if (hall != null) hall.TorchScale = 1f;
            foreach (var m in modules) if (m.t != null) m.t.localPosition = m.rest;
            foreach (var m in modules) if (m.t != null) m.t.gameObject.SetActive(true);

            if (fakeRoot != null) Destroy(fakeRoot.gameObject);
            fakeRoot = null;
            fakeBoards.Clear();
            dimmed.Clear();
            modules.Clear();
            inLobby = false;
            hallHidden = false;
            IsTransitioning = false;
        }
    }
}
