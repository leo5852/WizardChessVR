using UnityEngine;
using UnityEngine.SceneManagement;
using WizardChess.Core;
using WizardChess.Environment;
using WizardChess.Player;

namespace WizardChess.AI
{
    /// <summary>
    /// AI 생각 중 연출 (기획 #8 "생각 표시"): 상대 킹 머리 위에 마법진이 떠서 천천히 돈다.
    /// 상대 차례가 시작되면 나타나고, 상대가 수를 정하면 사라진다.
    /// </summary>
    /// <remarks>
    /// <para>마법진 면은 킹 바닥과 평행하게(수평으로) 눕힌다. 색은 상대 진영의 룬 발광 색(PieceGlow)을 따른다:
    /// 상대가 흑이면 시안, 백이면 금빛.</para>
    /// <para>ChessScene의 AiThinkingCircle 오브젝트에 붙어 있어 인스펙터에서 높이·크기 등을 조절한다.
    /// 씬에 없으면(다른 테스트 씬 등) GameFlow가 있는 씬이 열릴 때 기본값으로 스스로 생긴다. 그림은 Resources/WizardChess/ThinkingCircle.png,
    /// 재질은 PlayerFade(URP Unlit 반투명)를 복제해 더하기 합성으로 바꿔 쓴다. 판 하나에 사각형 하나라 성능 부담은 거의 없다.
    /// 선 둘레의 번지는 빛은 그림에 미리 구워 두었다 (실행 중 블러 계산 없음).</para>
    /// </remarks>
    public class AiThinkingCircle : MonoBehaviour
    {
        [Header("자리·크기 (Play 중에 바꾸면 바로 보인다)")]
        [Tooltip("킹 꼭대기에서 마법진까지 높이 (킹 높이 대비 비율. 0이면 킹 머리에 닿고 1이면 킹 키만큼 위).\n" +
                 "마법진이 수평이라 눈높이와 비슷하면 옆에서 본 얇은 선이 된다. 탑승 중에 잘 안 보이면 올린다")]
        [Range(0f, 1.5f)] [SerializeField] float heightAboveKing = 0.3f;
        [Tooltip("마법진 지름 (칸 한 변 대비 배율). 그림 둘레에 번짐용 여백이 있어 선의 지름은 이 값의 약 86%")]
        [Range(0.5f, 4f)] [SerializeField] float diameterInSquares = 2.3f;
        [Header("움직임·빛")]
        [Tooltip("한 바퀴 도는 데 걸리는 시간 (초)")]
        [SerializeField] float secondsPerTurn = 8f;
        [Tooltip("나타나고 사라지는 시간 (초)")]
        [SerializeField] float fadeTime = 0.25f;
        [Tooltip("빛 세기. 1이면 룬 발광 색 그대로")]
        [Range(0f, 2f)] [SerializeField] float intensity = 1f;
        [Tooltip("숨 쉬듯 밝아졌다 어두워지는 폭 (0이면 일정)")]
        [Range(0f, 1f)] [SerializeField] float pulse = 0.25f;

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        GameFlow flow;
        BoardView view;
        PieceGlow glow;
        MeshRenderer quad;
        Material material;
        bool thinking;
        float alpha, angle;
        GameObject king;
        Renderer[] kingRenderers;
        BoardGeometry geometry;
        int kingX = -1, kingY = -1;

        // ───────────────────────── 자동 생성 ─────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

        static void Ensure()
        {
            if (FindAnyObjectByType<AiThinkingCircle>() != null) return;
            var flow = FindAnyObjectByType<GameFlow>();
            if (flow == null) return;
            new GameObject(nameof(AiThinkingCircle)).AddComponent<AiThinkingCircle>();
        }

        // ───────────────────────── 준비 ─────────────────────────

        void Awake()
        {
            flow = FindAnyObjectByType<GameFlow>();
            view = FindAnyObjectByType<BoardView>();
            glow = FindAnyObjectByType<PieceGlow>();
            Build();
        }

        void Build()
        {
            var texture = Resources.Load<Texture2D>("WizardChess/ThinkingCircle");
            var template = Resources.Load<Material>("WizardChess/PlayerFade");
            if (texture == null || template == null)
            {
                Debug.LogWarning("[WizardChess AI] 생각 중 마법진 그림(Resources/WizardChess/ThinkingCircle)이나 재질(PlayerFade)이 없어 마법진을 띄우지 않습니다");
                enabled = false;
                return;
            }
            // URP Unlit 반투명을 더하기 합성으로: 어두운 홀에서 빛나는 선처럼 보인다. 아래에서 올려다봐도 보이게 양면
            material = new Material(template) { name = "ThinkingCircle (Additive)" };
            material.SetTexture(BaseMapId, texture);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.renderQueue = 3100;

            var go = new GameObject("Circle");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = FlatQuad();
            quad = go.AddComponent<MeshRenderer>();
            quad.sharedMaterial = material;
            quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quad.receiveShadows = false;
            quad.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            quad.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            quad.enabled = false;
        }

        // 지름 1인 수평 사각형 (XZ 평면, 위가 +Y). 킹 바닥과 같은 방향으로 눕혀 있다
        static Mesh FlatQuad()
        {
            var m = new Mesh { name = "ThinkingCircleQuad" };
            m.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f), new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.RecalculateBounds();
            return m;
        }

        void OnEnable()
        {
            if (flow == null) return;
            flow.OnTurnStart += HandleTurnStart;
            flow.OnMoveDecided += HandleMoveDecided;
            flow.OnGameOver += HandleGameOver;
            flow.OnGameStarted += HandleStop;
        }

        void OnDisable()
        {
            if (flow == null) return;
            flow.OnTurnStart -= HandleTurnStart;
            flow.OnMoveDecided -= HandleMoveDecided;
            flow.OnGameOver -= HandleGameOver;
            flow.OnGameStarted -= HandleStop;
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        // ───────────────────────── 이벤트 ─────────────────────────

        void HandleTurnStart(PieceColor side)
        {
            thinking = side != flow.PlayerColor;
            if (thinking) FindKing(side);
        }

        void HandleMoveDecided(Move move) => thinking = false;
        void HandleGameOver(GameResult result) => thinking = false;
        void HandleStop() => thinking = false;

        void FindKing(PieceColor side)
        {
            kingX = kingY = -1;
            for (int x = 0; x < 8 && kingX < 0; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = flow.GetPiece(x, y);
                    if (!p.IsEmpty && p.Type == PieceType.King && p.Color == side) { kingX = x; kingY = y; break; }
                }
            // 칸 정보는 처음 쓸 때 한 번 읽는다 (BoardView.Start 뒤라야 읽힌다)
            if (geometry == null || !geometry.IsValid) geometry = new BoardGeometry(view);
            king = kingX >= 0 ? geometry.FindPieceObject(kingX, kingY) : null;
            kingRenderers = king != null ? king.GetComponentsInChildren<Renderer>() : null;

        }

        // ───────────────────────── 매 프레임 ─────────────────────────

        void LateUpdate()
        {
            if (quad == null) return;
            alpha = Mathf.MoveTowards(alpha, thinking && king != null ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            quad.enabled = alpha > 0f && king != null;
            if (!quad.enabled) return;

            // 킹 모델의 실제 크기로 높이·지름을 정한다 (탑승하면 판이 커지므로 매 프레임 다시 잰다)
            Bounds b = KingBounds();
            Transform board = view != null ? view.transform : null;
            Vector3 up = board != null ? board.up : Vector3.up;
            float square = SquareSize();
            Transform t = quad.transform;
            t.position = new Vector3(b.center.x, b.max.y, b.center.z) + up * (b.size.y * heightAboveKing);
            angle = (angle + Time.deltaTime * 360f / Mathf.Max(0.5f, secondsPerTurn)) % 360f;
            Quaternion flat = board != null ? board.rotation : Quaternion.identity;
            t.rotation = Quaternion.AngleAxis(angle, up) * flat;
            t.localScale = Vector3.one * square * diameterInSquares;

            // 상대 진영 룬 색 (상대가 흑이면 시안, 백이면 금빛)
            bool opponentWhite = flow.PlayerColor == PieceColor.Black;
            Color c = glow != null ? glow.GlowColor(opponentWhite)
                                   : (opponentWhite ? new Color32(0xFF, 0xC8, 0x5A, 0xFF) : new Color32(0x00, 0xFF, 0xFE, 0xFF));
            float breathe = 1f - pulse * 0.5f * (1f + Mathf.Sin(Time.time * 2.4f));
            c *= intensity * breathe;
            c.a = alpha;
            material.SetColor(BaseColorId, c);
        }

        Bounds KingBounds()
        {
            var renderers = kingRenderers;
            if (renderers == null || renderers.Length == 0) return new Bounds(king.transform.position, Vector3.one * 0.1f);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        // 칸 한 변 길이 (월드). 옆 칸과의 거리로 잰다
        float SquareSize()
        {
            if (geometry == null || !geometry.IsValid) return 0.1f;
            float s = geometry.SquareSizeWorld;
            return s > 0f ? s : 0.1f;
        }
    }
}
