using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>바닥 표시용 평면 메시(바닥에 눕힌 XZ 평면, 위를 향함)와 반투명 머티리얼을 만든다.</summary>
    /// <remarks>크기는 칸 한 변 = 1 기준. 같은 모양은 한 번만 만들어 재사용한다.</remarks>
    public static class MarkerMeshes
    {
        const int Segments = 40;
        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        /// <summary>정사각형 면 (한 변 size)</summary>
        public static Mesh Square(float size)
        {
            return Cached("sq" + size, () =>
            {
                float h = size * 0.5f;
                return Build(new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) },
                             new[] { 0, 1, 2, 0, 2, 3 });
            });
        }

        /// <summary>원판 (반지름 r)</summary>
        public static Mesh Disc(float r)
        {
            return Cached("disc" + r, () =>
            {
                var v = new List<Vector3> { Vector3.zero };
                var t = new List<int>();
                for (int i = 0; i <= Segments; i++)
                {
                    float a = i * Mathf.PI * 2f / Segments;
                    v.Add(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r));
                    if (i > 0) { t.Add(0); t.Add(i + 1); t.Add(i); }
                }
                return Build(v.ToArray(), t.ToArray());
            });
        }

        /// <summary>고리 (안쪽·바깥쪽 반지름)</summary>
        public static Mesh Ring(float inner, float outer)
        {
            return Cached("ring" + inner + "_" + outer, () =>
            {
                var v = new List<Vector3>();
                var t = new List<int>();
                for (int i = 0; i <= Segments; i++)
                {
                    float a = i * Mathf.PI * 2f / Segments;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    v.Add(dir * inner);
                    v.Add(dir * outer);
                    if (i > 0)
                    {
                        int b = i * 2;
                        t.AddRange(new[] { b - 2, b + 1, b - 1, b - 2, b, b + 1 });
                    }
                }
                return Build(v.ToArray(), t.ToArray());
            });
        }

        /// <summary>정사각형 테두리 (안쪽·바깥쪽 반 변)</summary>
        public static Mesh SquareFrame(float innerHalf, float outerHalf)
        {
            return Cached("frame" + innerHalf + "_" + outerHalf, () =>
            {
                float i = innerHalf, o = outerHalf;
                var v = new[]
                {
                    new Vector3(-o, 0, -o), new Vector3(-o, 0, o), new Vector3(o, 0, o), new Vector3(o, 0, -o),
                    new Vector3(-i, 0, -i), new Vector3(-i, 0, i), new Vector3(i, 0, i), new Vector3(i, 0, -i),
                };
                var t = new[]
                {
                    0, 1, 5, 0, 5, 4,   // 왼쪽
                    1, 2, 6, 1, 6, 5,   // 위
                    2, 3, 7, 2, 7, 6,   // 오른쪽
                    3, 0, 4, 3, 4, 7,   // 아래
                };
                return Build(v, t);
            });
        }

        /// <summary>
        /// 반투명 단색 머티리얼. Resources/WizardChess/PlayerFade(URP Unlit 반투명)를 복제해 쓴다.
        /// 없으면 불투명 Unlit으로 대신한다.
        /// </summary>
        public static Material CreateMaterial(Color color, int renderQueue)
        {
            Material m;
            var template = Resources.Load<Material>("WizardChess/PlayerFade");
            if (template != null) m = new Material(template);
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                m = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            m.renderQueue = renderQueue;
            return m;
        }

        static Mesh Cached(string key, System.Func<Mesh> make)
        {
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = make();
            m.name = "Marker_" + key;
            cache[key] = m;
            return m;
        }

        static Mesh Build(Vector3[] v, int[] t)
        {
            var m = new Mesh { vertices = v, triangles = t };
            var n = new Vector3[v.Length];
            for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
            m.normals = n;
            m.RecalculateBounds();
            return m;
        }
    }
}
