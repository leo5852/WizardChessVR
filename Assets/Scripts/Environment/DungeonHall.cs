using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WizardChess.Player;

namespace WizardChess.Environment
{
    /// <summary>
    /// 대국 배경: 체스판 둘레에 석조 홀(바닥·벽·기둥·계단·횃불)을 짓는다.
    /// </summary>
    /// <remarks>
    /// <para>보드가 움직일 수 있는 범위(룸 스케일이면 플레이 영역 + 보드 한 판 크기) 바깥에만 기둥·벽·계단을 둬서 기물·칸과 겹치지 않게 한다.</para>
    /// <para>기획 #10대로 배경은 방에 고정한다. 블링크로 보드가 옮겨져도 홀은 움직이지 않는다.</para>
    /// <para>모듈은 Asset Store "Dungeon Modular Pack"(프라이빗 서브모듈 Assets/_Licensed/Dungeon)이다. 서브모듈이 없으면 칸이 비어 아무것도 짓지 않는다.</para>
    /// </remarks>
    public class DungeonHall : MonoBehaviour
    {
        [SerializeField] BoardView boardView;
        [Tooltip("홀을 지으면 화면에서만 숨길 오브젝트 (예: 임시 바닥 Plane). 충돌판은 남겨 발밑이 꺼지지 않게 한다")]
        [SerializeField] GameObject[] hideWhenBuilt;

        [Header("모듈 (Assets/_Licensed/Dungeon/Prefabs)")]
        [Tooltip("Tile_A: 피벗에서 +X·-Z로 4m. 천장은 Z축 180° 뒤집어 쓴다 (샘플 씬과 같음)")]
        [SerializeField] GameObject floorTile;
        [Tooltip("Wall_A: 4m × 4m")]
        [SerializeField] GameObject wall;
        [Tooltip("Wall_C: 4m × 2m (벽 맨 윗단, 층계참 앞면)")]
        [SerializeField] GameObject wallHalf;
        [Tooltip("Wall_B: 아치 문이 뚫린 4m 벽 (층계참 뒷벽 가운데)")]
        [SerializeField] GameObject archWall;
        [Tooltip("Pillar_A: 4m 기둥")]
        [SerializeField] GameObject pillar;
        [Tooltip("Pillar_B: 2m 기둥 (맨 윗단)")]
        [SerializeField] GameObject pillarTop;
        [Tooltip("Step_A: 4m 폭, 4m 깊이로 2m 올라간다 (피벗 쪽이 낮음)")]
        [SerializeField] GameObject stairs;
        [Tooltip("Handrail_A: 2m 난간")]
        [SerializeField] GameObject handrail;
        [Tooltip("Handrail_B: 난간 기둥")]
        [SerializeField] GameObject handrailPost;
        [SerializeField] GameObject wallTorch;

        [Header("크기")]
        [Tooltip("모듈 격자 (m)")]
        [SerializeField] float grid = 4f;
        [Tooltip("보드가 움직일 수 있는 범위에서 기둥까지 더 띄울 거리 (m)")]
        [SerializeField] float clearMargin = 0.6f;
        [Tooltip("천장 높이 (m). 4m·2m 모듈로 쌓으므로 2의 배수")]
        [SerializeField] float ceilingHeight = 10f;
        [Tooltip("계단 폭 (m). 4의 배수")]
        [SerializeField] float stairsWidth = 8f;

        [Header("하늘")]
        [Tooltip("계단 위 아치 문 너머로 보일 하늘 방향 (스카이박스 회전 0일 때의 Y 각도). FS003_Night는 0이 달 쪽")]
        [SerializeField] float skyViewYaw = 0f;
        [Tooltip("홀 방향에 맞춰 하늘을 돌린다 (보드 방향은 방마다 달라서 실행 중에 맞춘다)")]
        [SerializeField] bool rotateSkyToDoor = true;

        [Header("횃불 (플레이 중에 바꿔도 모든 횃불에 바로 반영)")]
        [SerializeField] Color torchColor = new Color(1f, 0.84f, 0.66f);
        [SerializeField] float torchIntensity = 3f;
        [SerializeField] float torchRange = 10f;
        [Tooltip("실제 빛을 내는 횃불 수 (Quest 성능 때문에 제한). 나머지는 불꽃만 보인다")]
        [SerializeField] int maxTorchLights = 8;
        [Tooltip("횃불 밝기 흔들림 (0이면 고정). 물체당 빛 4개 제한 때문에 흔들리면 어떤 횃불을 받을지가 프레임마다 바뀌어 빛이 툭툭 끊긴다. 그래서 기본은 0")]
        [SerializeField] float flicker = 0f;

        public Color TorchColor => torchColor;
        public float TorchIntensity => torchIntensity;
        /// <summary>횃불 밝기 배율 (대기 공간에서 0으로 두었다가 대국 시작 때 1로 올린다)</summary>
        public float TorchScale { get; set; } = 1f;
        public float TorchRange => torchRange;
        public float Flicker => flicker;

        /// <summary>홀을 다 지었는지</summary>
        public bool IsBuilt { get; private set; }
        /// <summary>홀 바닥 타일과 발밑 충돌판 (대기 공간은 바닥만 미리 보여 주고 나머지를 시작 때 짓는다)</summary>
        public readonly List<Transform> FloorParts = new List<Transform>();
        /// <summary>비워 둔 영역의 반폭 (m). 이 안에는 아무것도 두지 않는다.</summary>
        public float ClearHalfSize { get; private set; }

        IEnumerator Start()
        {
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            yield return null;   // BoardView가 판을 만들 때까지

            if (floorTile == null || wall == null)
            {
                Debug.LogWarning("[WizardChess 배경] 던전 모듈이 비어 홀을 짓지 않습니다 (프라이빗 서브모듈 Assets/_Licensed 확인)");
                yield break;
            }

            var placer = FindAnyObjectByType<RoomBoardPlacer>();
            if (placer != null)
            {
                float warnAt = Time.unscaledTime + PlaceWaitWarning;
                while (!placer.IsPlaced)
                {
                    if (Time.unscaledTime > warnAt)
                    {
                        Debug.LogWarning("[WizardChess 배경] 보드 배치를 기다리는 중이라 홀을 아직 못 짓습니다");
                        warnAt = float.MaxValue;
                    }
                    yield return null;
                }
            }

            // 판 칸이 늦게 만들어질 수 있어 몇 프레임 더 기다려 본다
            for (int i = 0; i < GeometryRetryFrames && !Build(placer); i++) yield return null;
            if (!IsBuilt) Debug.LogWarning("[WizardChess 배경] 판 위치를 몰라 홀을 짓지 못했습니다");
        }

        const float PlaceWaitWarning = 5f;   // 보드 배치를 이만큼(초) 기다려도 안 되면 경고
        const int GeometryRetryFrames = 30;

        /// <summary>홀을 짓는다. 판 위치를 아직 모르면 false</summary>
        bool Build(RoomBoardPlacer placer)
        {
            if (IsBuilt) return true;
            var geometry = new BoardGeometry(boardView);
            if (!geometry.IsValid) return false;

            float boardSize = geometry.SquareSizeWorld * 8f;
            Vector3 boardCenter = (geometry.SquareTopWorld(0, 0) + geometry.SquareTopWorld(7, 7)) * 0.5f;
            Vector3 center;
            float floorY;
            if (placer != null)
            {
                // 블링크로 보드가 플레이 영역 밖으로 한 판 크기만큼 나갈 수 있다.
                // 대국 시작 때는 내 진영 첫 줄 뒤에 서므로 판이 그만큼(StartBehindDistance) 더 멀리 뻗는다
                center = placer.Area.Center;
                floorY = placer.Area.Center.y;
                ClearHalfSize = Mathf.Max(placer.Area.Width, placer.Area.Depth) * 0.5f + boardSize + placer.StartBehindDistance + clearMargin;
            }
            else
            {
                center = boardCenter;
                floorY = boardCenter.y;
                ClearHalfSize = boardSize * 0.5f + clearMargin;
            }

            // 모두 원점·무회전 상태에서 지은 뒤 한 번에 옮긴다
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            float h = Mathf.Max(2f * grid, Mathf.Ceil((ClearHalfSize + 1.5f) / grid) * grid);   // 홀 반폭 (옆벽·앞벽 위치)

            // 배치는 Dungeon Modular Pack 샘플 씬(DemoScene)을 따른다:
            // 기둥은 벽에 4m 간격으로 박고, 홀 끝에 계단 → 2m 높이 층계참 → 아치 문이 뚫린 뒷벽, 천장은 바닥 타일을 뒤집어 덮는다.
            // 샘플은 계단이 -Z 쪽이고 여기선 보드 앞(+Z) 쪽이라 Z를 뒤집어 놓는다.
            var torches = new List<(Vector3 pos, Vector3 facing, int priority)>();
            float stairsStart = h, landingStart = h + grid, back = h + 2f * grid;   // z 위치
            BuildFloorAndCeiling(h, landingStart, back);
            BuildWalls(h, back);
            BuildStairs(h, stairsStart, landingStart, back);
            BuildPillars(h, back, stairsStart, torches);
            BuildTorches(torches);

            Vector3 forward = Vector3.ProjectOnPlane(geometry.Forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            transform.SetPositionAndRotation(new Vector3(center.x, floorY - 0.01f, center.z), Quaternion.LookRotation(forward.normalized, Vector3.up));
            ContainBoard(geometry);   // 플레이 영역 밖에서 시작했으면 판이 벽에 걸리지 않게 홀을 민다

            if (rotateSkyToDoor) RotateSkyToDoor();

            if (hideWhenBuilt != null)
                foreach (var go in hideWhenBuilt)
                    if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.enabled = false;
            IsBuilt = true;
            Debug.Log("[WizardChess 배경] 홀 완성: 반폭 " + h.ToString("0") + "m, 비운 영역 반폭 " + ClearHalfSize.ToString("0.0") + "m");
            return true;
        }

        /// <summary>
        /// 판(과 둘레 clearMargin)이 비워 둔 영역 안에 들도록 홀을 수평으로 민다. 대국을 시작해 판을 다시 깔 때 부른다.
        /// </summary>
        /// <remarks>
        /// <para>홀은 대기 공간에서 플레이 영역 가운데를 기준으로 지어지는데, 판은 시작할 때 플레이어가 선 자리(내 진영 뒤)에 깔린다.
        /// 영역 가장자리나 영역 밖(경계를 못 읽는 Quest Link 등)에서 시작하면 판이 벽·기둥과 겹칠 수 있어서, 그때만 민다.</para>
        /// <para>바닥 무늬가 같게 모듈 격자(grid) 단위로만 민다. 시작 때 홀이 솟는 연출 직전이라 밀려도 눈에 띄지 않는다.</para>
        /// </remarks>
        /// <returns>밀었으면 true</returns>
        public bool ContainBoard(BoardGeometry geometry)
        {
            if (!geometry.IsValid) return false;
            float sq = geometry.SquareSizeWorld;
            Vector3 boardCenter = (geometry.SquareTopWorld(0, 0) + geometry.SquareTopWorld(7, 7)) * 0.5f;
            Transform board = geometry.Board;
            float half = 4f * sq + clearMargin;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = boardCenter + board.right * ((i & 1) == 0 ? -half : half) + board.forward * ((i & 2) == 0 ? -half : half);
                Vector3 local = transform.InverseTransformPoint(corner);
                minX = Mathf.Min(minX, local.x); maxX = Mathf.Max(maxX, local.x);
                minZ = Mathf.Min(minZ, local.z); maxZ = Mathf.Max(maxZ, local.z);
            }
            float dx = ShiftToContain(minX, maxX), dz = ShiftToContain(minZ, maxZ);
            if (dx == 0f && dz == 0f) return false;
            transform.position += transform.right * dx + transform.forward * dz;
            Debug.Log("[WizardChess 배경] 판이 비운 영역 밖이라 홀을 옮김: 옆 " + dx.ToString("0") + "m, 앞 " + dz.ToString("0") + "m");
            return true;
        }

        /// <summary>[min, max]가 [-ClearHalfSize, ClearHalfSize] 안에 들도록 홀이 움직일 거리 (격자 단위로 올림)</summary>
        float ShiftToContain(float min, float max)
        {
            float c = ClearHalfSize;
            float need = 0f;
            if (max - min > 2f * c) need = (min + max) * 0.5f;   // 너무 크면 가운데만 맞춘다
            else if (max > c) need = max - c;
            else if (min < -c) need = min + c;
            if (Mathf.Abs(need) < 0.01f) return 0f;
            return Mathf.Sign(need) * Mathf.Ceil(Mathf.Abs(need) / grid) * grid;
        }

        // ───────────────────────── 부분별 ─────────────────────────

        const float Landing = 2f;   // 층계참 높이 = 계단 한 벌이 올라가는 높이

        void BuildFloorAndCeiling(float h, float landingStart, float back)
        {
            // 발밑 충돌판: 홀 바닥(층계참 앞벽까지)을 덮는 상자 하나 (윗면이 바닥 높이)
            var col = new GameObject("FloorCollider").AddComponent<BoxCollider>();
            FloorParts.Add(col.transform);
            col.transform.SetParent(transform, false);
            col.center = new Vector3(0f, -0.25f, (landingStart - h) * 0.5f);
            col.size = new Vector3(2f * h, 0.5f, landingStart + h);

            for (float x = -h; x < h - 0.01f; x += grid)
            {
                // 바닥은 층계참 앞벽까지 깐다. 계단 시작선에서 끊으면 계단 양옆(층계참 앞벽 앞) 바닥이 비어 하늘이 보인다
                for (float z = -h + grid; z <= landingStart + 0.01f; z += grid)
                    FloorParts.Add(Spawn(floorTile, new Vector3(x, 0f, z), 0f).transform);
                Spawn(floorTile, new Vector3(x, Landing, back), 0f);                 // 층계참 바닥
                // 천장: Z축 180°면 타일이 피벗에서 -X·-Z로 펼쳐지고 아래를 향한다
                for (float z = -h + grid; z <= back + 0.01f; z += grid)
                {
                    var c = Spawn(floorTile, new Vector3(x + grid, ceilingHeight, z), Quaternion.Euler(0f, 0f, 180f));
                    foreach (var r in c.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        void BuildWalls(float h, float back)
        {
            // 옆벽: 앞벽부터 뒷벽까지 바닥에서 천장까지
            for (float z = -h; z < back - 0.01f; z += grid)
            {
                StackWall(new Vector3(h, 0f, z + grid), 90f, 0f);    // 동 (피벗에서 -Z로)
                StackWall(new Vector3(-h, 0f, z), -90f, 0f);         // 서 (피벗에서 +Z로)
            }
            // 앞벽 (플레이어 뒤)
            for (float x = -h; x < h - 0.01f; x += grid)
                StackWall(new Vector3(x + grid, 0f, -h), 180f, 0f);
            // 뒷벽: 층계참 위에, 가운데는 아치 문 (문 너머는 비워 하늘이 보이게)
            for (float x = -h - grid * 0.5f; x < h - 0.01f; x += grid)
            {
                bool center = Mathf.Abs(x + grid * 0.5f) < 0.01f;
                StackWall(new Vector3(x, Landing, back), 0f, Landing, center ? archWall : null);
            }
        }

        void BuildStairs(float h, float stairsStart, float landingStart, float back)
        {
            float half = stairsWidth * 0.5f;
            // Step_A는 피벗에서 +X·-Z로 펼쳐지고 -Z 쪽이 높다 → Y 180°로 +Z 쪽(층계참)이 높게
            if (stairs != null)
                for (float x = -half; x < half - 0.01f; x += grid)
                    Spawn(stairs, new Vector3(x + grid, 0f, stairsStart), 180f);
            // 층계참 앞면 (계단 양옆)
            for (float x = -h; x < h - 0.01f; x += grid)
                if (x + grid <= -half + 0.01f || x >= half - 0.01f)
                    Spawn(wallHalf != null ? wallHalf : wall, new Vector3(x + grid, 0f, landingStart), 180f);
            // 층계참 가장자리 난간 (계단 양옆, 2m씩) 과 난간 기둥
            for (float x = -h; x < h - 0.01f; x += 2f)
            {
                if (x + 2f > -half + 0.01f && x < half - 0.01f) continue;   // 계단 앞은 비운다
                if (handrail != null) Spawn(handrail, new Vector3(x, Landing, landingStart), 0f);
                if (handrailPost != null)
                {
                    if (x > -h + 0.01f) Spawn(handrailPost, new Vector3(x, Landing, landingStart), 0f);
                    if (x + 2f < h - 0.01f) Spawn(handrailPost, new Vector3(x + 2f, Landing, landingStart), 0f);
                }
            }
        }

        void BuildPillars(float h, float back, float stairsStart, List<(Vector3 pos, Vector3 facing, int priority)> torches)
        {
            // 옆벽 기둥 (4m 간격, 벽에 반쯤 박힘)
            for (float z = -h; z <= back + 0.01f; z += grid)
            {
                bool corner = Mathf.Abs(z + h) < 0.01f || Mathf.Abs(z - back) < 0.01f;
                float baseY = z > stairsStart + grid + 0.01f ? Landing : 0f;
                foreach (float side in new[] { -1f, 1f })
                {
                    var pos = new Vector3(side * h, baseY, z);
                    StackPillar(pos);
                    // 옆벽 횃불은 하나 걸러 하나만 불을 켠다. 좌우는 같은 자리끼리 켜서 대칭으로
                    int k = Mathf.RoundToInt((z + h) / grid);
                    if (!corner && z < stairsStart + grid - 0.01f)
                        torches.Add((pos + new Vector3(-side * 0.2f, 2f, 0f), new Vector3(-side, 0f, 0f), k % 2 == 1 ? 1 : Unlit));
                }
            }
            // 앞벽 기둥
            for (float x = -h + grid; x < h - 0.01f; x += grid)
                StackPillar(new Vector3(x, 0f, -h));
            // 계단 양옆 기둥 (계단 1m 앞), 홀 안쪽을 향해 횃불
            float half = stairsWidth * 0.5f;
            foreach (float side in new[] { -1f, 1f })
            {
                var pos = new Vector3(side * half, 0f, stairsStart - 1f);
                StackPillar(pos);
                torches.Add((pos + new Vector3(-side * 0.2f, 2f, 0f), new Vector3(-side, 0f, 0f), 1));
            }
            // 뒷벽 기둥 (층계참 위, 아치 문 양옆), 아치 문 양옆 횃불
            for (float x = -h + 2f; x < h - 0.01f; x += grid)
                StackPillar(new Vector3(x, Landing, back));
            torches.Add((new Vector3(-grid * 0.5f, Landing + 2f, back - 0.2f), Vector3.back, 0));
            torches.Add((new Vector3(grid * 0.5f, Landing + 2f, back - 0.2f), Vector3.back, 0));
        }

        /// <summary>4m 벽을 쌓고 남는 2m는 Wall_C로. first가 있으면 맨 아랫단만 그걸로.</summary>
        void StackWall(Vector3 pos, float yaw, float baseY, GameObject first = null)
        {
            float y = baseY;
            bool isFirst = true;
            while (y + grid <= ceilingHeight + 0.01f)
            {
                Spawn(isFirst && first != null ? first : wall, new Vector3(pos.x, y, pos.z), yaw);
                y += grid; isFirst = false;
            }
            if (ceilingHeight - y >= 1.99f && wallHalf != null) Spawn(wallHalf, new Vector3(pos.x, y, pos.z), yaw);
        }

        /// <summary>4m 기둥을 쌓고 남는 2m는 Pillar_B로 천장까지</summary>
        void StackPillar(Vector3 pos)
        {
            if (pillar == null) return;
            float y = pos.y;
            while (y + grid <= ceilingHeight + 0.01f) { Spawn(pillar, new Vector3(pos.x, y, pos.z), 0f); y += grid; }
            if (ceilingHeight - y >= 1.99f && pillarTop != null) Spawn(pillarTop, new Vector3(pos.x, y, pos.z), 0f);
        }

        const int Unlit = 9;   // 이 우선순위의 횃불은 불을 켜지 않는다 (모형만)

        void BuildTorches(List<(Vector3 pos, Vector3 facing, int priority)> mounts)
        {
            if (wallTorch == null) return;
            // 우선순위가 같으면 보드(원점)에 가까운 쪽부터, 같은 거리는 좌우 짝이 붙어 있게 정렬한다.
            // 빛 개수 제한(짝수)에 걸려도 좌우 한 짝이 같이 켜지거나 같이 꺼진다
            mounts.Sort((a, b) =>
            {
                int c = a.priority.CompareTo(b.priority);
                if (c == 0) c = Mathf.Abs(a.pos.z).CompareTo(Mathf.Abs(b.pos.z));
                if (c == 0) c = a.pos.z.CompareTo(b.pos.z);
                if (c == 0) c = Mathf.Abs(a.pos.x).CompareTo(Mathf.Abs(b.pos.x));
                if (c == 0) c = a.pos.x.CompareTo(b.pos.x);
                return c;
            });
            int lit = 0;
            int limit = maxTorchLights - maxTorchLights % 2;   // 좌우 짝이 갈리지 않게 짝수로
            foreach (var m in mounts)
            {
                var t = Spawn(wallTorch, m.pos, Quaternion.LookRotation(m.facing).eulerAngles.y);
                if (m.priority >= Unlit || lit >= limit) { unlitTorches.Add((t.transform, m.pos, m.facing)); continue; }
                lit++;
                AddTorchLight(t.transform, m.pos, m.facing);
            }
        }

        readonly List<(Transform torch, Vector3 pos, Vector3 facing)> unlitTorches = new List<(Transform, Vector3, Vector3)>();

        /// <summary>
        /// 꺼 둔 횃불까지 모두 켠다 (시안 확인용, 플레이 중 디버그 메뉴에서 부른다).
        /// 빛 개수 제한을 넘기므로 Quest 성능은 보장하지 않는다.
        /// </summary>
        public int LightAllTorches()
        {
            int n = 0;
            foreach (var u in unlitTorches)
                if (u.torch != null) { AddTorchLight(u.torch, transform.TransformPoint(u.pos), transform.TransformDirection(u.facing)); n++; }
            unlitTorches.Clear();
            return n;
        }

        /// <summary>횃불 앞에 빛을 단다. pos·facing은 월드 좌표 (Build 중에는 홀이 원점이라 로컬과 같다)</summary>
        void AddTorchLight(Transform torch, Vector3 pos, Vector3 facing)
        {
            var lightGo = new GameObject("TorchLight");
            lightGo.transform.SetParent(torch, false);
            lightGo.transform.position = pos + facing * 0.35f + Vector3.up * 0.55f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = torchColor;
            light.intensity = torchIntensity;
            light.range = torchRange;
            light.shadows = LightShadows.None;
            lightGo.AddComponent<TorchFlicker>().Setup(this);
        }

        /// <summary>문(+Z) 방향으로 skyViewYaw 쪽 하늘이 보이게 스카이박스를 돌린다. 에셋을 바꾸지 않게 복사본에 적용한다.</summary>
        void RotateSkyToDoor()
        {
            var sky = RenderSettings.skybox;
            if (sky == null || !sky.HasProperty("_Rotation")) return;
            // 스카이박스 셰이더의 _Rotation은 하늘 내용을 그 각도만큼 반대(-Y)로 돌린다
            float doorYaw = transform.eulerAngles.y;
            var copy = new Material(sky) { name = sky.name + " (문 방향)" };
            copy.SetFloat("_Rotation", Mathf.Repeat(skyViewYaw - doorYaw, 360f));
            RenderSettings.skybox = copy;
        }

        // ───────────────────────── 도우미 ─────────────────────────

        GameObject Spawn(GameObject prefab, Vector3 localPos, float yaw)
        {
            return Spawn(prefab, localPos, Quaternion.Euler(0f, yaw, 0f));
        }

        GameObject Spawn(GameObject prefab, Vector3 localPos, Quaternion rotation)
        {
            var go = Instantiate(prefab, transform);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rotation * prefab.transform.localRotation;
            return go;
        }
    }

    /// <summary>횃불 빛을 흔들고, DungeonHall의 횃불 색·밝기·범위를 매 프레임 따라간다.</summary>
    public class TorchFlicker : MonoBehaviour
    {
        Light lightComp;
        DungeonHall hall;
        float seed;

        public void Setup(DungeonHall owner)
        {
            lightComp = GetComponent<Light>();
            hall = owner;
            seed = Random.value * 100f;
        }

        void Update()
        {
            if (lightComp == null || hall == null) return;
            float n = Mathf.PerlinNoise(seed, Time.time * 3f) - 0.5f;
            lightComp.color = hall.TorchColor;
            lightComp.range = hall.TorchRange;
            lightComp.intensity = hall.TorchIntensity * hall.TorchScale * (1f + n * 2f * hall.Flicker);
        }
    }
}
