using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WizardChess.UI
{
    /// <summary>
    /// UI 그래픽(Image 등)의 정점을 부모 CurvedCanvas의 원통 면으로 휜다.
    /// 넓은 삼각형은 MaxSegment 폭 이하가 될 때까지 가로로 나눠 매끄럽게 휜다.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public class CurvedMeshEffect : BaseMeshEffect
    {
        static readonly List<UIVertex> s_In = new List<UIVertex>();
        static readonly List<UIVertex> s_Out = new List<UIVertex>();
        const int MaxDepth = 16;   // 혹시 모를 무한 분할 방지

        CurvedCanvas curved;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            if (curved == null) curved = GetComponentInParent<CurvedCanvas>();
            if (curved == null || !curved.isActiveAndEnabled) return;

            s_In.Clear();
            vh.GetUIVertexStream(s_In);   // 삼각형 목록 (정점 3개씩)

            // 휘는 계산은 캔버스 루트 좌표에서 한다
            Matrix4x4 toRoot = curved.transform.worldToLocalMatrix * transform.localToWorldMatrix;
            Matrix4x4 fromRoot = toRoot.inverse;
            for (int i = 0; i < s_In.Count; i++)
            {
                UIVertex v = s_In[i];
                v.position = toRoot.MultiplyPoint3x4(v.position);
                s_In[i] = v;
            }

            s_Out.Clear();
            float max = Mathf.Max(1f, curved.MaxSegment);
            for (int i = 0; i + 2 < s_In.Count; i += 3)
                Tessellate(s_In[i], s_In[i + 1], s_In[i + 2], max, 0);

            for (int i = 0; i < s_Out.Count; i++)
            {
                UIVertex v = s_Out[i];
                v.position = fromRoot.MultiplyPoint3x4(curved.Bend(v.position));
                s_Out[i] = v;
            }

            vh.Clear();
            vh.AddUIVertexTriangleStream(s_Out);
        }

        // 가로 폭이 max보다 넓으면 가로 차이가 가장 큰 변의 중점에서 둘로 나눈다. 감는 방향은 그대로 둔다.
        static void Tessellate(UIVertex a, UIVertex b, UIVertex c, float max, int depth)
        {
            float minX = Mathf.Min(a.position.x, Mathf.Min(b.position.x, c.position.x));
            float maxX = Mathf.Max(a.position.x, Mathf.Max(b.position.x, c.position.x));
            if (maxX - minX <= max || depth >= MaxDepth)
            {
                s_Out.Add(a); s_Out.Add(b); s_Out.Add(c);
                return;
            }

            float ab = Mathf.Abs(a.position.x - b.position.x);
            float bc = Mathf.Abs(b.position.x - c.position.x);
            float ca = Mathf.Abs(c.position.x - a.position.x);
            depth++;
            if (ab >= bc && ab >= ca)
            {
                UIVertex m = Lerp(a, b);
                Tessellate(a, m, c, max, depth);
                Tessellate(m, b, c, max, depth);
            }
            else if (bc >= ca)
            {
                UIVertex m = Lerp(b, c);
                Tessellate(a, b, m, max, depth);
                Tessellate(a, m, c, max, depth);
            }
            else
            {
                UIVertex m = Lerp(c, a);
                Tessellate(a, b, m, max, depth);
                Tessellate(m, b, c, max, depth);
            }
        }

        static UIVertex Lerp(UIVertex a, UIVertex b)
        {
            return new UIVertex
            {
                position = (a.position + b.position) * 0.5f,
                normal = (a.normal + b.normal) * 0.5f,
                tangent = (a.tangent + b.tangent) * 0.5f,
                color = Color32.Lerp(a.color, b.color, 0.5f),
                uv0 = (a.uv0 + b.uv0) * 0.5f,
                uv1 = (a.uv1 + b.uv1) * 0.5f,
                uv2 = (a.uv2 + b.uv2) * 0.5f,
                uv3 = (a.uv3 + b.uv3) * 0.5f,
            };
        }
    }
}
