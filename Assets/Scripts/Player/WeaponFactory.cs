using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>만든 무기와 그 끝(포인터가 나가는 곳)</summary>
    public struct WeaponInstance
    {
        public GameObject Root;
        /// <summary>포인터 빛줄기가 나가는 곳. +Z가 무기가 향하는 방향</summary>
        public Transform Tip;
        /// <summary>룩(활)일 때 시위 위·아래 끝 (그 외 null)</summary>
        public Transform BowTop, BowBottom;
    }

    /// <summary>
    /// 기물별 무기 (기획 #5 "기물별 무기"). 프리팹이 없으면 도형으로 임시 무기를 만든다.
    /// </summary>
    /// <remarks>
    /// <para>킹 셉터 약 50cm(왕관 끝), 퀸 장검 약 90cm(칼끝), 룩 활 위아래 약 90cm(손잡이 앞), 비숍 지팡이 약 90cm(맨 위 끝, 끝이 구부러짐), 나이트 창 약 90cm(창끝).</para>
    /// <para>쥐는 곳: 장검·창은 아래쪽 손잡이, 활은 가운데, 셉터·지팡이는 가운데쯤(아래쪽 절반이 손 아래로).
    /// 컨트롤러 기준 +Z가 앞(가리키는 방향), 단위는 실제 m.</para>
    /// <para>무기 프리팹을 넣을 때: 손잡이를 원점에, 끝을 +Z로. 끝 위치에 "Tip"이라는 빈 자식을 두면 포인터가 거기서 나간다
    /// (없으면 원점에서 0.9m 앞). 활은 "BowTop"·"BowBottom" 자식이 있으면 시위를 그 사이에 건다.</para>
    /// </remarks>
    public static class WeaponFactory
    {
        static readonly Color Metal = new Color(0.8f, 0.82f, 0.88f);
        static readonly Color Wood = new Color(0.45f, 0.3f, 0.18f);
        static readonly Color Gold = new Color(0.95f, 0.78f, 0.3f);
        static readonly Color Gem = new Color(0.55f, 0.75f, 1f);

        public static WeaponInstance Create(PieceType type, GameObject prefab, Material material)
        {
            if (prefab != null) return FromPrefab(type, prefab);

            var root = new GameObject("Weapon_" + type);
            var w = new WeaponInstance { Root = root };
            switch (type)
            {
                case PieceType.King:     // 셉터 약 50cm, 가운데쯤 쥠: -0.2 ~ +0.3
                    Rod(root, -0.2f, 0.27f, 0.022f, Gold, material);
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0, 0.3f), new Vector3(0.07f, 0.07f, 0.07f), Quaternion.identity, Gold, material);
                    for (int i = 0; i < 4; i++)   // 왕관 뾰족
                    {
                        Quaternion r = Quaternion.Euler(0, 0, i * 90f);
                        Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.345f) + r * new Vector3(0.025f, 0, 0), new Vector3(0.012f, 0.012f, 0.05f), r, Gold, material);
                    }
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0, -0.205f), Vector3.one * 0.035f, Quaternion.identity, Gold, material);
                    w.Tip = TipAt(root, 0.37f);
                    break;

                case PieceType.Queen:    // 장검 약 90cm, 아래 손잡이: 손잡이 -0.06~0.08, 가드 0.09, 날 0.1~0.9
                    Rod(root, -0.06f, 0.08f, 0.03f, Wood, material);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.09f), new Vector3(0.18f, 0.025f, 0.03f), Quaternion.identity, Gold, material);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.47f), new Vector3(0.045f, 0.01f, 0.74f), Quaternion.identity, Metal, material);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.86f), new Vector3(0.032f, 0.01f, 0.06f), Quaternion.Euler(0, 45f, 0), Metal, material);
                    w.Tip = TipAt(root, 0.9f);
                    break;

                case PieceType.Rook:     // 활 위아래 약 90cm, 가운데 손잡이. 팔(림)은 위아래(Y)로 휘어 있다
                    Part(root, PrimitiveType.Cube, Vector3.zero, new Vector3(0.035f, 0.12f, 0.035f), Quaternion.identity, Wood, material);
                    Limb(root, 1f, material);
                    Limb(root, -1f, material);
                    w.BowTop = Marker(root, "BowTop", new Vector3(0, 0.45f, -0.08f));
                    w.BowBottom = Marker(root, "BowBottom", new Vector3(0, -0.45f, -0.08f));
                    w.Tip = TipAt(root, 0.08f);
                    break;

                case PieceType.Bishop:   // 지팡이 약 90cm, 가운데쯤 쥠: -0.4 ~ +0.45, 끝이 구부러짐
                    Rod(root, -0.4f, 0.42f, 0.026f, Wood, material);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.04f, 0.47f), new Vector3(0.022f, 0.05f, 0.022f), Quaternion.Euler(45f, 0, 0), Wood, material);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.08f, 0.44f), new Vector3(0.02f, 0.035f, 0.02f), Quaternion.Euler(150f, 0, 0), Wood, material);
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0.035f, 0.42f), Vector3.one * 0.05f, Quaternion.identity, Gem, material);
                    w.Tip = TipAt(root, 0.5f);
                    break;

                default:                 // 나이트 창 약 90cm, 아래 손잡이: 0 ~ 0.9, 손 보호판 0.08
                    Rod(root, -0.05f, 0.7f, 0.028f, Wood, material);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0, 0.08f), new Vector3(0.11f, 0.005f, 0.11f), Quaternion.Euler(90f, 0, 0), Metal, material);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.78f), new Vector3(0.04f, 0.04f, 0.16f), Quaternion.identity, Metal, material);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.87f), new Vector3(0.022f, 0.022f, 0.06f), Quaternion.Euler(0, 0, 45f), Metal, material);
                    w.Tip = TipAt(root, 0.9f);
                    break;
            }
            return w;
        }

        static WeaponInstance FromPrefab(PieceType type, GameObject prefab)
        {
            var root = Object.Instantiate(prefab);
            root.name = "Weapon_" + type;
            foreach (var i in root.GetComponentsInChildren<XRBaseInteractable>(true)) Object.Destroy(i);
            foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(rb);
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);   // 레이저가 무기에 막히지 않게
            var w = new WeaponInstance
            {
                Root = root,
                Tip = BoardGeometry.FindDeepChild(root.transform, "Tip"),
                BowTop = BoardGeometry.FindDeepChild(root.transform, "BowTop"),
                BowBottom = BoardGeometry.FindDeepChild(root.transform, "BowBottom"),
            };
            if (w.Tip == null) w.Tip = TipAt(root, 0.9f);
            return w;
        }

        // ───────────────────────── 도형 ─────────────────────────

        /// <summary>Z축 방향 막대 (from ~ to, m)</summary>
        static void Rod(GameObject root, float from, float to, float thickness, Color color, Material material)
        {
            float len = to - from;
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0, (from + to) * 0.5f), new Vector3(thickness, len * 0.5f, thickness),
                 Quaternion.Euler(90f, 0, 0), color, material);
        }

        /// <summary>활 팔: 손잡이에서 위(sign=1) 또는 아래(-1)로 뒤로 살짝 휘어진 세 마디</summary>
        static void Limb(GameObject root, float sign, Material material)
        {
            Vector3 prev = new Vector3(0, 0.06f * sign, 0);
            Vector3[] pts = { new Vector3(0, 0.2f * sign, -0.015f), new Vector3(0, 0.34f * sign, -0.045f), new Vector3(0, 0.45f * sign, -0.08f) };
            foreach (var p in pts)
            {
                Vector3 mid = (prev + p) * 0.5f, d = p - prev;
                Part(root, PrimitiveType.Cylinder, mid, new Vector3(0.022f, d.magnitude * 0.5f, 0.022f),
                     Quaternion.FromToRotation(Vector3.up, d.normalized), Wood, material);
                prev = p;
            }
        }

        static void Part(GameObject root, PrimitiveType shape, Vector3 pos, Vector3 scale, Quaternion rot, Color color, Material material)
        {
            var go = GameObject.CreatePrimitive(shape);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (material != null) r.sharedMaterial = material;
            r.material.color = color;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Transform TipAt(GameObject root, float z) => Marker(root, "Tip", new Vector3(0, 0, z));

        static Transform Marker(GameObject root, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            t.localPosition = pos;
            t.localRotation = Quaternion.identity;
            return t;
        }
    }
}
