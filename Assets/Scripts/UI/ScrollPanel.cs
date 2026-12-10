using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace WizardChess.UI
{
    /// <summary>
    /// 양피지 스크롤 위에 잉크로 쓴 글자 (UI 공통 부품). 안내 바·차례 표시·바닥 글자가 쓴다.
    /// </summary>
    /// <remarks>
    /// <para>스크롤 메쉬(UiTheme.scrollMesh)를 복사해, 양쪽 두루마리는 그대로 두고 가운데 양피지만 가로로 늘인다(9-slice처럼 정점을 구간별로 옮김).
    /// 그래서 글자가 길어도 두루마리가 뚱뚱해지지 않는다.</para>
    /// <para>이 오브젝트의 +Z가 보는 사람에게서 멀어지는 쪽이다(정면이 -Z). 머리 쪽을 보게 하려면 LookRotation(오브젝트 - 머리).</para>
    /// <para>테마(UiTheme)가 없으면 <see cref="IsValid"/>가 false이고, 쓰는 쪽은 예전 모양으로 그린다.</para>
    /// </remarks>
    public class ScrollPanel : MonoBehaviour
    {
        UiTheme theme;
        Mesh mesh;
        Vector3[] baseVertices, work;
        MeshRenderer meshRenderer;
        float scale = 1f, stretch = 1f, height = 0.1f, textWidth = 0.3f;
        float unrollStart = -1f, unrollSeconds;

        /// <summary>스크롤 위 글자</summary>
        public TextMeshPro Text { get; private set; }
        public bool IsValid => theme != null && mesh != null;
        /// <summary>이 오브젝트 원점에서 양피지 앞면까지 z (지금 크기 기준, 뒤쪽 +)</summary>
        public float FrontOffset => IsValid ? theme.frontZ * scale : 0f;
        /// <summary>글자 영역 높이 / 스크롤(양피지) 높이</summary>
        public const float TextHeightRatio = 0.6f;
        /// <summary>양피지 안쪽 좌우 여백 (스크롤 높이 대비)</summary>
        public const float SidePaddingRatio = 0.12f;

        static readonly Dictionary<TMP_FontAsset, float> lineHeightPerFontSize = new Dictionary<TMP_FontAsset, float>();

        /// <summary>스크롤을 만든다. 테마가 없으면 글자만 있는 오브젝트가 된다(IsValid=false).</summary>
        public static ScrollPanel Create(string name, Transform parent = null, bool bold = false)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var panel = go.AddComponent<ScrollPanel>();
            panel.Build(bold);
            return panel;
        }

        void Build(bool bold)
        {
            theme = UiTheme.Load();
            if (theme != null && theme.scrollMesh != null)
            {
                var body = new GameObject("Scroll");
                body.transform.SetParent(transform, false);
                body.layer = 2;   // Ignore Raycast: 포인터가 걸리지 않게
                mesh = Instantiate(theme.scrollMesh);
                mesh.name = "ScrollPanel";
                baseVertices = mesh.vertices;
                work = new Vector3[baseVertices.Length];
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                meshRenderer = body.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = theme.scrollMaterial;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(transform, false);
            Text = textGo.AddComponent<TextMeshPro>();
            TMP_FontAsset f = theme != null ? (bold && theme.boldFont != null ? theme.boldFont : theme.font) : null;
            if (f != null) Text.font = f;
            Text.alignment = TextAlignmentOptions.Center;
            Text.textWrappingMode = TextWrappingModes.NoWrap;
            Text.overflowMode = TextOverflowModes.Overflow;
            Text.color = theme != null ? theme.ink : Color.white;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        /// <summary>
        /// 크기를 정한다. height = 스크롤 양피지 높이(m), width = 글자 영역 폭(m).
        /// </summary>
        public void SetLayout(float height, float width)
        {
            this.height = Mathf.Max(0.01f, height);
            textWidth = Mathf.Max(0.01f, width);
            if (!IsValid)
            {
                Text.rectTransform.sizeDelta = new Vector2(textWidth, this.height * TextHeightRatio);
                return;
            }
            scale = this.height / theme.parchmentHeight;
            float middle = textWidth + 2f * SidePaddingRatio * this.height;           // 늘인 양피지 폭 (m)
            stretch = Mathf.Max(0.05f, middle / (2f * theme.rollStartX * scale));
            Apply(unrollStart >= 0f ? CurrentUnroll() : 1f);
            Text.rectTransform.sizeDelta = new Vector2(textWidth, this.height * TextHeightRatio);
            Text.transform.localPosition = new Vector3(0f, 0f, theme.frontZ * scale - 0.002f);
        }

        /// <summary>
        /// 글자를 쓰고 글자 길이에 맞춰 스크롤 폭을 정한다 (한 줄). height = 스크롤 높이(m).
        /// </summary>
        public void SetText(string message, float height, float minWidth, float maxWidth)
        {
            this.height = Mathf.Max(0.01f, height);
            Text.enableAutoSizing = false;
            Text.fontSize = FontSizeFor(Text.font, this.height * TextHeightRatio * 0.8f);
            Text.text = message;
            float preferred = Text.GetPreferredValues(message, 100f, 100f).x;
            if (preferred > maxWidth)
            {
                // 너무 길면 글자를 줄여 최대 폭에 맞춘다
                Text.fontSize *= maxWidth / preferred;
                preferred = maxWidth;
            }
            SetLayout(this.height, Mathf.Clamp(preferred + 0.01f, minWidth, maxWidth));
        }

        /// <summary>
        /// 여러 줄 글자 ('\n'으로 나눔). 글자 크기는 한 줄 높이(스크롤 글자 영역 ÷ 줄 수)에 맞추고, 폭은 가장 긴 줄에 맞춘다.
        /// </summary>
        public void SetText(string message, float height, float minWidth, float maxWidth, int lines)
        {
            if (lines <= 1) { SetText(message, height, minWidth, maxWidth); return; }
            this.height = Mathf.Max(0.01f, height);
            Text.enableAutoSizing = false;
            Text.fontSize = FontSizeFor(Text.font, this.height * TextHeightRatio * 0.85f / lines);
            Text.text = message;
            float preferred = Text.GetPreferredValues(message, 100f, 100f).x;
            if (preferred > maxWidth)
            {
                Text.fontSize *= maxWidth / preferred;
                preferred = maxWidth;
            }
            SetLayout(this.height, Mathf.Clamp(preferred + 0.01f, minWidth, maxWidth));
        }

        /// <summary>잉크 색</summary>
        public Color Ink
        {
            get => Text.color;
            set => Text.color = value;
        }

        /// <summary>가운데부터 양옆으로 펼쳐지며 나타난다.</summary>
        public void Unroll(float seconds = 0.25f)
        {
            if (!IsValid || seconds <= 0f) return;
            unrollStart = Time.time;
            unrollSeconds = seconds;
            Apply(0.05f);
            Text.alpha = 0f;
        }

        void Update()
        {
            if (unrollStart < 0f) return;
            float k = CurrentUnroll();
            Apply(k);
            Text.alpha = Mathf.Clamp01((k - 0.6f) / 0.4f);
            if (k >= 1f) unrollStart = -1f;
        }

        float CurrentUnroll() => Mathf.SmoothStep(0.05f, 1f, Mathf.Clamp01((Time.time - unrollStart) / Mathf.Max(0.01f, unrollSeconds)));

        /// <summary>정점 옮기기: 두루마리(|x| > c)는 모양 그대로 바깥으로 밀고, 양피지(|x| ≤ c)만 늘인다.</summary>
        void Apply(float open)
        {
            if (!IsValid) return;
            float c = theme.rollStartX;
            float k = stretch * Mathf.Clamp(open, 0.01f, 1f);
            for (int i = 0; i < baseVertices.Length; i++)
            {
                Vector3 v = baseVertices[i];
                float ax = Mathf.Abs(v.x);
                float x = ax <= c ? v.x * k : Mathf.Sign(v.x) * (c * k + (ax - c));
                work[i] = new Vector3(x, v.y, v.z) * scale;
            }
            mesh.vertices = work;
            mesh.RecalculateBounds();
        }

        /// <summary>한 줄 높이가 lineHeight(m)가 되는 글자 크기 (글꼴마다 한 번 재서 기억)</summary>
        public static float FontSizeFor(TMP_FontAsset font, float lineHeight)
        {
            if (font == null) return lineHeight * 10f;
            if (!lineHeightPerFontSize.TryGetValue(font, out float perSize))
            {
                var probe = new GameObject("FontProbe").AddComponent<TextMeshPro>();
                probe.font = font;
                probe.enableAutoSizing = false;
                probe.fontSize = 10f;
                perSize = probe.GetPreferredValues("가A", 100f, 100f).y / 10f;
                if (Application.isPlaying) Destroy(probe.gameObject); else DestroyImmediate(probe.gameObject);
                if (perSize <= 0f) perSize = 0.1f;
                lineHeightPerFontSize[font] = perSize;
            }
            return lineHeight / perSize;
        }
    }
}
