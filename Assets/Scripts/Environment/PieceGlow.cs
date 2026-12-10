using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Environment
{
    /// <summary>
    /// 기물 룬·장식 발광 색·밝기·번짐. 플레이 중에 Inspector에서 바꾸면 판 위 기물에 바로 반영된다.
    /// </summary>
    /// <remarks>
    /// <para>재질 에셋은 건드리지 않고 MaterialPropertyBlock으로 덮어쓴다 (플레이 중 바꾼 값이 에셋에 남지 않게).
    /// 진영은 재질 이름 끝(_White / _Black)으로 가른다. 새로 생긴 기물(승진 등)은 주기적으로 다시 찾아 적용한다.</para>
    /// <para>번짐: 발광 맵(흑백 마스크)을 GPU에서 1/4 크기로 줄여 흐리게 한 뒤, 원래 마스크 위에 max로 겹친 텍스처를
    /// 기물마다(발광 맵마다) 하나씩 절반 크기로 만들어 쓴다. 원래 글자 모양은 그대로 남고 바깥으로만 빛이 번진다.
    /// 번짐 값이 바뀔 때만 다시 만든다 (매 프레임 비용 없음). 번짐 반경 0이면 원래 발광 맵을 그대로 쓴다.</para>
    /// <para>HDR이 꺼져 있어 밝기는 1 근처가 적당하고, 1.3을 넘기면 색이 하얗게 날아간다.</para>
    /// </remarks>
    public class PieceGlow : MonoBehaviour
    {
        [Header("백 (금빛)")]
        [SerializeField] Color whiteColor = new Color32(0xFF, 0xC8, 0x5A, 0xFF);
        [Range(0f, 2f)] [SerializeField] float whiteIntensity = 1f;

        [Header("흑 (시안)")]
        [SerializeField] Color blackColor = new Color32(0x00, 0xFF, 0xFE, 0xFF);
        [Range(0f, 2f)] [SerializeField] float blackIntensity = 1f;

        [Header("번짐 (글자 바깥으로 퍼지는 빛)")]
        [Tooltip("번지는 반경 (발광 맵 1024px 기준 픽셀). 0이면 번짐 없음")]
        [Range(0f, 48f)] [SerializeField] float blurRadius = 35f;
        [Tooltip("번진 빛 세기. 클수록 글자 가까이가 더 밝게 번진다")]
        [Range(0f, 3f)] [SerializeField] float blurStrength = 0.5f;
        [SerializeField] Shader blurShader;

        [Tooltip("새로 생긴 기물을 다시 찾는 간격(초)")]
        [SerializeField] float rescanInterval = 0.5f;

        const int Downsample = 4;   // 흐리게 할 때 줄이는 배율 (작게 흐려야 싸고 부드럽다)
        // 번짐 텍스처는 원래 발광 맵의 절반 크기로 만든다. 1024²를 그대로 쓰면 기물 12종에 약 64MB라 Quest에 부담이 커서, 512²로 약 17MB까지 줄인다
        const int GlowMapScale = 2;

        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        static readonly int DirId = Shader.PropertyToID("_Dir");
        static readonly int StrengthId = Shader.PropertyToID("_Strength");
        static readonly int BlurTexId = Shader.PropertyToID("_BlurTex");

        readonly HashSet<Renderer> applied = new HashSet<Renderer>();
        readonly List<Renderer> found = new List<Renderer>();   // 다시 찾을 때 매번 배열을 새로 만들지 않게 재사용
        readonly List<Renderer> extraFound = new List<Renderer>();
        // 보드 밖에 있지만 같은 발광을 받을 것 (손에 든 무기 등). 지워지면 저절로 빠진다
        static readonly List<Transform> extraRoots = new List<Transform>();

        /// <summary>진영의 룬 발광 색 (밝기 포함). 백은 금빛, 흑은 시안. 다른 연출(AI 생각 중 마법진 등)도 같은 색을 쓰게 한다</summary>
        public Color GlowColor(bool white) => white ? whiteColor * whiteIntensity : blackColor * blackIntensity;

        /// <summary>보드 밖 오브젝트(손에 든 무기 등)도 기물과 같은 발광 색·밝기·번짐을 받게 한다. 재질 이름이 _White/_Black으로 끝나야 한다</summary>
        public static void Include(Transform root)
        {
            if (root != null && !extraRoots.Contains(root)) extraRoots.Add(root);
        }
        readonly Dictionary<Texture, RenderTexture> glowMaps = new Dictionary<Texture, RenderTexture>();
        MaterialPropertyBlock block;
        Material blurMaterial;
        Color lastWhite, lastBlack;
        float lastRadius = -1f, lastStrength = -1f;
        float nextScan;

        void OnEnable()
        {
            block = new MaterialPropertyBlock();
            if (blurShader == null) blurShader = Shader.Find("Hidden/WizardChess/PieceGlowBlur");
            if (blurShader != null && blurMaterial == null) blurMaterial = new Material(blurShader) { hideFlags = HideFlags.HideAndDontSave };
            applied.Clear();
            nextScan = 0f;
        }

        void OnDisable()
        {
            // 덮어쓴 값을 걷어 재질 원래 발광으로 돌린다. 안 걷으면 아래에서 지운 번짐 텍스처를 계속 가리켜 기물 전체가 빛난다
            foreach (var r in applied) if (r != null) r.SetPropertyBlock(null);
            applied.Clear();
            foreach (var rt in glowMaps.Values) if (rt != null) { rt.Release(); Destroy(rt); }
            glowMaps.Clear();
            if (blurMaterial != null) { Destroy(blurMaterial); blurMaterial = null; }
        }

        void LateUpdate()
        {
            Color w = whiteColor * whiteIntensity, b = blackColor * blackIntensity;
            bool blurChanged = !Mathf.Approximately(blurRadius, lastRadius) || !Mathf.Approximately(blurStrength, lastStrength);
            bool changed = blurChanged || w != lastWhite || b != lastBlack;
            if (blurChanged)
            {
                lastRadius = blurRadius; lastStrength = blurStrength;
                foreach (var pair in glowMaps) Bake(pair.Key, pair.Value);
            }
            if (changed) { lastWhite = w; lastBlack = b; applied.Clear(); }
            if (!changed && Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + rescanInterval;

            // Quest에서 앱이 멈췄다 돌아오면 RenderTexture 내용이 날아갈 수 있다. 기물은 같은 텍스처를 가리키므로 다시 만들어 굽기만 하면 된다
            foreach (var pair in glowMaps)
                if (pair.Value != null && !pair.Value.IsCreated()) { pair.Value.Create(); Bake(pair.Key, pair.Value); }

            GetComponentsInChildren(true, found);
            extraRoots.RemoveAll(t => t == null);
            foreach (var t in extraRoots)
            {
                t.GetComponentsInChildren(true, extraFound);
                found.AddRange(extraFound);
            }
            foreach (var r in found)
            {
                if (applied.Contains(r)) continue;
                var mat = r.sharedMaterial;
                if (mat == null) continue;
                bool isWhite = mat.name.EndsWith("_White"), isBlack = mat.name.EndsWith("_Black");
                if (!isWhite && !isBlack) continue;
                r.GetPropertyBlock(block);
                block.SetColor(EmissionColorId, isWhite ? w : b);
                var src = mat.GetTexture(EmissionMapId);
                if (src != null) block.SetTexture(EmissionMapId, GlowMapFor(src));
                r.SetPropertyBlock(block);
                applied.Add(r);
            }
            applied.RemoveWhere(r => r == null);
        }

        /// <summary>번짐을 넣은 발광 맵. 번짐이 꺼져 있거나 셰이더가 없으면 원래 맵</summary>
        Texture GlowMapFor(Texture src)
        {
            if (blurMaterial == null || blurRadius <= 0.01f || blurStrength <= 0.01f) return src;
            if (!glowMaps.TryGetValue(src, out var rt) || rt == null)
            {
                rt = new RenderTexture(Mathf.Max(8, src.width / GlowMapScale), Mathf.Max(8, src.height / GlowMapScale), 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = src.name + " (번짐)", useMipMap = true, autoGenerateMips = true,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
                };
                rt.Create();
                glowMaps[src] = rt;
                Bake(src, rt);
            }
            return rt;
        }

        void Bake(Texture src, RenderTexture dst)
        {
            if (src == null || dst == null || blurMaterial == null) return;
            if (blurRadius <= 0.01f || blurStrength <= 0.01f) { Graphics.Blit(src, dst); return; }

            int lw = Mathf.Max(8, src.width / Downsample), lh = Mathf.Max(8, src.height / Downsample);
            var half = RenderTexture.GetTemporary(src.width / 2, src.height / 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var a = RenderTexture.GetTemporary(lw, lh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var t = RenderTexture.GetTemporary(lw, lh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            half.filterMode = a.filterMode = t.filterMode = FilterMode.Bilinear;
            Graphics.Blit(src, half);   // 2배씩 줄여야 픽셀을 건너뛰지 않는다
            Graphics.Blit(half, a);

            // 9탭 가우시안 한 번이 반경 약 4탭. 반경이 크면 탭 간격을 넓히지 않고 여러 번 돌려 띠무늬를 막는다
            float radiusLow = blurRadius * src.width / 1024f / Downsample;
            int passes = Mathf.Max(1, Mathf.CeilToInt(radiusLow / 6f));
            float step = Mathf.Max(0.5f, radiusLow / (4f * Mathf.Sqrt(passes)));
            for (int p = 0; p < passes; p++)
            {
                blurMaterial.SetVector(DirId, new Vector4(step, 0f, 0f, 0f));
                Graphics.Blit(a, t, blurMaterial, 0);
                blurMaterial.SetVector(DirId, new Vector4(0f, step, 0f, 0f));
                Graphics.Blit(t, a, blurMaterial, 0);
            }

            blurMaterial.SetTexture(BlurTexId, a);
            blurMaterial.SetFloat(StrengthId, blurStrength);
            Graphics.Blit(src, dst, blurMaterial, 1);

            RenderTexture.ReleaseTemporary(half);
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(t);
        }
    }
}
