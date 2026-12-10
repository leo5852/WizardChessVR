using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>
    /// 궤적 가이드 (기획 #5): 잡힐 기물 앞에 무기가 지나갈 길을 빛나는 화살표로 보여 준다.
    /// </summary>
    /// <remarks>
    /// <para>킹 = 아래에서 위로 곧은 화살표, 퀸 = 가로(오→왼), 비숍 = 플레이어를 향한 둥근 화살표(원 그리기), 나이트 = 앞으로 뻗는 화살표,
    /// 룩 = 시위를 당길 방향(뒤로) 화살표 + 잡힐 기물에 과녁.</para>
    /// <para>약 5초가 지나도 성공하지 않으면 더 밝게 깜빡인다(<see cref="Emphasize"/>). 눈부신 섬광은 쓰지 않는다(기획 #10).</para>
    /// </remarks>
    public class CaptureGuide
    {
        readonly Color color = new Color(1f, 0.85f, 0.35f, 0.55f);
        GameObject arrow, target;
        Material material;
        bool emphasized;

        /// <summary>가이드를 띄운다.</summary>
        /// <param name="gesture">기물별 동작</param>
        /// <param name="victimCenter">잡힐 기물 가운데(월드)</param>
        /// <param name="head">플레이어 머리</param>
        public void Show(CaptureGesture gesture, Vector3 victimCenter, Transform head)
        {
            Hide();
            if (head == null) return;
            if (material == null) material = MarkerMeshes.CreateMaterial(color, 3100);
            emphasized = false;

            Vector3 toPlayer = head.position - victimCenter;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 1e-4f) toPlayer = -Vector3.ProjectOnPlane(head.forward, Vector3.up);
            toPlayer.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, -toPlayer);   // 플레이어 기준 오른쪽
            float chest = head.position.y - 0.4f;

            // 화살표는 잡힐 기물과 플레이어 사이, 기물 쪽에 가깝게
            Vector3 center = new Vector3(victimCenter.x, chest, victimCenter.z) + toPlayer * 0.25f;
            Vector3 dir, normal;
            float length = 0.6f;
            switch (gesture)
            {
                case CaptureGesture.Raise:
                    dir = Vector3.up; normal = toPlayer; center.y = head.position.y - 0.15f; length = 0.7f; break;
                case CaptureGesture.SlashLeft:
                    dir = -right; normal = toPlayer; break;
                case CaptureGesture.Circle:
                    // 원 그리기: 플레이어와 잡힐 기물 사이, 가슴 높이에 플레이어를 향한 둥근 화살표 (지름 약 70cm)
                    arrow = new GameObject("CaptureGuideCircle");
                    arrow.AddComponent<MeshFilter>().sharedMesh = CircleArrowMesh();
                    var cr = arrow.AddComponent<MeshRenderer>();
                    cr.sharedMaterial = material;
                    cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    Vector3 mid = new Vector3(victimCenter.x, head.position.y - 0.25f, victimCenter.z) + toPlayer * Mathf.Max(0.4f, Vector3.Distance(Flat(head.position), Flat(victimCenter)) * 0.5f);
                    arrow.transform.SetPositionAndRotation(mid, Quaternion.LookRotation(toPlayer, Vector3.up));
                    arrow.transform.localScale = Vector3.one * 0.35f;
                    return;
                case CaptureGesture.BowDraw:
                    // 시위를 당길 방향: 플레이어 쪽(뒤로). 바닥과 나란히 눕혀서 보이게
                    dir = toPlayer; normal = Vector3.up; center = head.position + Vector3.down * 0.35f - toPlayer * 0.35f; length = 0.35f;
                    target = BuildTarget(victimCenter, toPlayer);
                    break;
                default:
                    // 찌르기: 잡힐 기물 쪽으로 뻗는 화살표, 바닥과 나란히
                    dir = -toPlayer; normal = Vector3.up; center = new Vector3(victimCenter.x, chest, victimCenter.z) + toPlayer * 0.45f; break;
            }

            arrow = new GameObject("CaptureGuideArrow");
            arrow.AddComponent<MeshFilter>().sharedMesh = ArrowMesh();
            var r = arrow.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dir = Vector3.ProjectOnPlane(dir, normal).normalized;
            arrow.transform.SetPositionAndRotation(center, Quaternion.LookRotation(normal, Vector3.Cross(normal, dir)));
            arrow.transform.localScale = new Vector3(length, length, 1f);
        }

        /// <summary>오래 성공하지 않을 때 더 밝게 깜빡인다.</summary>
        public void Emphasize() => emphasized = true;

        /// <summary>매 프레임 부른다: 숨 쉬듯 밝아졌다 어두워짐 (강조 중이면 더 밝고 빠르게).</summary>
        public void Tick()
        {
            if (material == null || (arrow == null && target == null)) return;
            float speed = emphasized ? 6f : 2.5f;
            float a = emphasized ? Mathf.Lerp(0.45f, 0.95f, (Mathf.Sin(Time.time * speed) + 1f) * 0.5f)
                                 : Mathf.Lerp(0.3f, 0.6f, (Mathf.Sin(Time.time * speed) + 1f) * 0.5f);
            var c = color; c.a = a;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", c);
        }

        public void Hide()
        {
            if (arrow != null) Object.Destroy(arrow);
            if (target != null) Object.Destroy(target);
            arrow = target = null;
        }

        GameObject BuildTarget(Vector3 victimCenter, Vector3 toPlayer)
        {
            var go = new GameObject("CaptureGuideTarget");
            go.AddComponent<MeshFilter>().sharedMesh = MarkerMeshes.Ring(0.3f, 0.5f);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // 고리 메시는 바닥에 눕힌 모양이라, 플레이어 쪽을 보도록 세운다
            go.transform.SetPositionAndRotation(victimCenter + toPlayer * 0.05f, Quaternion.FromToRotation(Vector3.up, toPlayer));
            go.transform.localScale = Vector3.one * 0.35f;
            return go;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static Mesh arrowMesh, circleArrowMesh;

        /// <summary>XY 평면의 둥근 화살표 (반지름 1, 300° 호 + 끝에 화살촉), 법선 +Z</summary>
        static Mesh CircleArrowMesh()
        {
            if (circleArrowMesh != null) return circleArrowMesh;
            const int seg = 40;
            const float arc = 300f, rIn = 0.9f, rOut = 1.05f, start = 110f;
            var v = new System.Collections.Generic.List<Vector3>();
            var t = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = (start + arc * i / seg) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v.Add(d * rIn); v.Add(d * rOut);
                if (i > 0) { int k = v.Count - 4; t.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 }); }
            }
            // 화살촉: 호 끝에서 진행 방향(반시계)으로
            float e = (start + arc) * Mathf.Deg2Rad;
            Vector3 radial = new Vector3(Mathf.Cos(e), Mathf.Sin(e), 0f), tangent = new Vector3(-Mathf.Sin(e), Mathf.Cos(e), 0f);
            int b = v.Count;
            v.Add(radial * 0.78f); v.Add(radial * 1.17f); v.Add(radial * 0.975f + tangent * 0.3f);
            t.AddRange(new[] { b, b + 1, b + 2 });
            circleArrowMesh = new Mesh { name = "CaptureGuideCircle", vertices = v.ToArray(), triangles = t.ToArray() };
            circleArrowMesh.RecalculateNormals();
            circleArrowMesh.RecalculateBounds();
            return circleArrowMesh;
        }

        /// <summary>XY 평면의 화살표 (길이 1, +X 방향), 법선 +Z</summary>
        static Mesh ArrowMesh()
        {
            if (arrowMesh != null) return arrowMesh;
            float w = 0.06f, hw = 0.16f, shaftEnd = 0.2f;
            var v = new[]
            {
                new Vector3(-0.5f, -w, 0), new Vector3(-0.5f, w, 0), new Vector3(shaftEnd, w, 0), new Vector3(shaftEnd, -w, 0),
                new Vector3(shaftEnd, -hw, 0), new Vector3(shaftEnd, hw, 0), new Vector3(0.5f, 0, 0),
            };
            var t = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6 };
            arrowMesh = new Mesh { name = "CaptureGuideArrow", vertices = v, triangles = t };
            arrowMesh.RecalculateNormals();
            arrowMesh.RecalculateBounds();
            return arrowMesh;
        }
    }
}
