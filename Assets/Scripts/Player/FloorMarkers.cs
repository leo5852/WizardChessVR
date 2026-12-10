using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>바닥 표시 종류 (기획 #4 "색 규칙", Chess.com 방식)</summary>
    public enum MarkKind
    {
        /// <summary>파란 칸: 내 탑승 기물 칸 / 내 자리</summary>
        Boarded,
        /// <summary>옅은 파란 칸: 탑승 후보</summary>
        Candidate,
        /// <summary>진한 파란 칸: 포인터를 올린 탑승 후보</summary>
        CandidateHover,
        /// <summary>노란 칸: 지정한 기물, 상대 마지막 수</summary>
        Yellow,
        /// <summary>회색 점: 갈 수 있는 빈 칸 (캐슬링 칸 포함)</summary>
        Dot,
        /// <summary>회색 링: 잡을 수 있는 칸</summary>
        Ring,
        /// <summary>검은 테두리: 본인 이동 중 지금 서 있는 칸</summary>
        Border,
        /// <summary>빨간 칸: 체크된 킹</summary>
        Check,
        /// <summary>초록 칸: 내 탑승 기물이 갈 수 있는 칸 (지휘로 다른 기물을 골랐을 때의 초록 칸과 같은 색)</summary>
        Move,
    }

    /// <summary>
    /// 실제 보드 바닥에 깔리는 칸 표시. 이름 붙인 묶음(layer) 단위로 켜고 끈다.
    /// </summary>
    /// <remarks>
    /// <para>표시는 보드 오브젝트의 자식이라 블링크로 보드가 옮겨져도 같이 움직인다.
    /// BoardView의 칸 색(지휘용 노랑·초록)은 건드리지 않고 그 위에 겹쳐 그린다.</para>
    /// <para>색이 겹치면 포개진다(기획 #4): 예) 파란 칸 위의 회색 링.</para>
    /// <para>지휘 패널(개발 2)과 같은 색 뜻을 쓴다. 나중에 공통 표시 담당이 정해지면 이 컴포넌트를 공유하거나 옮기면 된다.</para>
    /// </remarks>
    public class FloorMarkers : MonoBehaviour
    {
        [SerializeField] BoardView boardView;
        [SerializeField] TMP_FontAsset labelFont;

        [Header("색 (반투명)")]
        [SerializeField] Color boarded = new Color(0.22f, 0.5f, 1f, 0.5f);
        [SerializeField] Color candidate = new Color(0.45f, 0.75f, 1f, 0.3f);
        [SerializeField] Color candidateHover = new Color(0.22f, 0.5f, 1f, 0.6f);
        [SerializeField] Color yellow = new Color(1f, 0.85f, 0.2f, 0.45f);
        [SerializeField] Color gray = new Color(0f, 0f, 0f, 0.3f);
        [SerializeField] Color border = new Color(0f, 0f, 0f, 0.85f);
        [SerializeField] Color check = new Color(0.95f, 0.15f, 0.12f, 0.55f);
        [Tooltip("갈 수 있는 칸 (BoardView의 moveTargetColor와 같은 초록, 반투명)")]
        [SerializeField] Color move = new Color(0.45f, 0.85f, 0.45f, 0.55f);

        class Layer
        {
            public readonly List<GameObject> marks = new List<GameObject>();
            public int used;
        }

        class Label
        {
            public TextMeshPro text;
            public WizardChess.UI.ScrollPanel scroll;   // 테마가 있으면 양피지 스크롤 위 잉크 글자
            public Vector2Int square;
            public Transform Root => scroll != null ? scroll.transform : text.transform;
        }

        readonly Dictionary<string, Layer> layers = new Dictionary<string, Layer>();
        readonly Dictionary<string, Label> labels = new Dictionary<string, Label>();
        readonly Dictionary<MarkKind, Material> materials = new Dictionary<MarkKind, Material>();
        BoardGeometry geometry;

        BoardGeometry Geometry
        {
            get
            {
                if (geometry == null || !geometry.IsValid) geometry = new BoardGeometry(boardView);
                return geometry;
            }
        }

        void Awake()
        {
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
        }

        // ───────────────────────── 공개 API ─────────────────────────

        /// <summary>layer 묶음을 squares 칸들의 kind 표시로 바꾼다 (이전 표시는 지움).</summary>
        public void Set(string layer, IEnumerable<Vector2Int> squares, MarkKind kind)
        {
            if (!Geometry.IsValid) return;
            Layer l = GetLayer(layer);
            l.used = 0;
            foreach (var sq in squares) Place(l, sq, kind);
            for (int i = l.used; i < l.marks.Count; i++) if (l.marks[i] != null) l.marks[i].SetActive(false);
        }

        /// <summary>칸 하나</summary>
        public void Set(string layer, Vector2Int square, MarkKind kind)
        {
            Set(layer, new[] { square }, kind);
        }

        /// <summary>layer 묶음을 지운다.</summary>
        public void Clear(string layer)
        {
            if (!layers.TryGetValue(layer, out var l)) return;
            foreach (var m in l.marks) if (m != null) m.SetActive(false);
            l.used = 0;
        }

        /// <summary>모든 표시와 글자를 지운다.</summary>
        public void ClearAll()
        {
            foreach (var key in layers.Keys) Clear(key);
            foreach (var key in labels.Keys) ClearLabel(key);
        }

        /// <summary>칸 위에 떠 있는 짧은 글자 (예: "퀸 d1", "내 자리"). 플레이어 쪽을 바라본다.</summary>
        public void SetLabel(string key, Vector2Int square, string message)
        {
            if (!labels.TryGetValue(key, out var lb) || lb.text == null)
            {
                lb = CreateLabel(key);
                labels[key] = lb;
            }
            lb.square = square;
            bool wasHidden = !lb.Root.gameObject.activeSelf;
            lb.Root.gameObject.SetActive(true);
            if (lb.scroll != null)
            {
                float sq = Geometry.IsValid ? Geometry.SquareSizeWorld : 1f;
                bool changed = lb.text.text != message;
                lb.scroll.SetText(message, sq * 0.4f, sq * 0.5f, sq * 3f);
                if (wasHidden || changed) lb.scroll.Unroll(0.2f);
            }
            else lb.text.text = message;
            UpdateLabel(lb);
        }

        public void ClearLabel(string key)
        {
            if (labels.TryGetValue(key, out var lb) && lb.text != null) lb.Root.gameObject.SetActive(false);
        }

        // ───────────────────────── 내부 ─────────────────────────

        void LateUpdate()
        {
            foreach (var lb in labels.Values)
                if (lb.text != null && lb.Root.gameObject.activeSelf) UpdateLabel(lb);
        }

        void UpdateLabel(Label lb)
        {
            if (!Geometry.IsValid) return;
            float sq = Geometry.SquareSizeWorld;
            Vector3 pos = Geometry.SquareTopWorld(lb.square.x, lb.square.y) + Vector3.up * (sq * 2.2f);
            lb.Root.position = pos;
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 look = pos - cam.transform.position;
                look.y = 0f;
                if (look.sqrMagnitude > 1e-6f) lb.Root.rotation = Quaternion.LookRotation(look, Vector3.up);
            }
            if (lb.scroll == null) lb.text.rectTransform.sizeDelta = new Vector2(sq * 2.4f, sq * 0.5f);
        }

        Label CreateLabel(string key)
        {
            // 테마(UiTheme)가 있으면 양피지 스크롤 위 잉크 글자
            var panel = WizardChess.UI.ScrollPanel.Create("FloorLabel_" + key, transform);
            if (panel.IsValid) return new Label { text = panel.Text, scroll = panel };
            Destroy(panel.gameObject);
            return new Label { text = CreateText(key) };
        }

        TextMeshPro CreateText(string key)
        {
            var go = new GameObject("FloorLabel_" + key);
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TextMeshPro>();
            if (labelFont == null) labelFont = PlayerHint.FindKoreanFont();
            if (labelFont != null) t.font = labelFont;
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.02f;
            t.fontSizeMax = 2f;
            t.alignment = TextAlignmentOptions.Center;
            t.color = Color.white;
            t.outlineWidth = 0.25f;
            t.outlineColor = new Color32(0, 0, 0, 220);
            return t;
        }

        Layer GetLayer(string name)
        {
            if (!layers.TryGetValue(name, out var l))
            {
                l = new Layer();
                layers[name] = l;
            }
            return l;
        }

        void Place(Layer l, Vector2Int sq, MarkKind kind)
        {
            if (sq.x < 0 || sq.x > 7 || sq.y < 0 || sq.y > 7) return;
            GameObject go;
            if (l.used < l.marks.Count && l.marks[l.used] != null) go = l.marks[l.used];
            else
            {
                go = new GameObject("FloorMark");
                go.AddComponent<MeshFilter>();
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (l.used < l.marks.Count) l.marks[l.used] = go; else l.marks.Add(go);
            }
            l.used++;

            go.GetComponent<MeshFilter>().sharedMesh = MeshFor(kind);
            go.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(kind);

            // 보드의 자식으로 두어 블링크로 보드가 옮겨져도 같이 움직이게 한다
            Transform board = Geometry.Board;
            float s = Geometry.LocalSquareSize;
            go.transform.SetParent(board, false);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * s;
            go.transform.localPosition = Geometry.SquareTopLocal(sq.x, sq.y) + Vector3.up * (s * Lift(kind));
            go.name = "FloorMark_" + kind + "_" + WizardChess.Core.Board.SquareName(sq.x, sq.y);
            go.SetActive(true);
        }

        // 겹칠 때 위아래 순서: 초록 칸(갈 수 있는 칸) < 다른 칸 채우기(노란·빨간 등) < 점·링 < 테두리
        static float Lift(MarkKind kind)
        {
            switch (kind)
            {
                case MarkKind.Move: return 0.012f;
                case MarkKind.Dot:
                case MarkKind.Ring: return 0.03f;
                case MarkKind.Border: return 0.04f;
                default: return 0.02f;
            }
        }

        static Mesh MeshFor(MarkKind kind)
        {
            switch (kind)
            {
                case MarkKind.Dot: return MarkerMeshes.Disc(0.16f);
                case MarkKind.Ring: return MarkerMeshes.Ring(0.4f, 0.48f);
                case MarkKind.Border: return MarkerMeshes.SquareFrame(0.42f, 0.5f);
                default: return MarkerMeshes.Square(0.98f);
            }
        }

        Material MaterialFor(MarkKind kind)
        {
            if (materials.TryGetValue(kind, out var m) && m != null) return m;
            Color c;
            switch (kind)
            {
                case MarkKind.Boarded: c = boarded; break;
                case MarkKind.Candidate: c = candidate; break;
                case MarkKind.CandidateHover: c = candidateHover; break;
                case MarkKind.Yellow: c = yellow; break;
                case MarkKind.Dot:
                case MarkKind.Ring: c = gray; break;
                case MarkKind.Border: c = border; break;
                case MarkKind.Move: c = move; break;
                default: c = check; break;
            }
            m = MarkerMeshes.CreateMaterial(c, 3000 + (int)(Lift(kind) * 100f));
            materials[kind] = m;
            return m;
        }
    }
}
