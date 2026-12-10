using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// Assets/Art/Pieces/(기물)_(색)/ 의 Meshy fbx·텍스처로 기물 프리팹 12종을 만들고 ChessScene의 BoardView에 연결한다.
    /// </summary>
    /// <remarks>
    /// 크기: 킹 높이를 1.6(칸 = 1 기준)으로 두고 나머지는 킹 대비 비율로 맞춘다. BoardView 자동 맞춤 배율이 약 1이 된다.
    /// 방향: 정면이 +Z가 되도록 기물별 Y 회전(Yaw)을 준다. 흑 기물은 BoardView가 180° 돌린다.
    /// 에셋을 다시 받으면 메뉴 "WizardChess/아트/기물 프리팹 다시 만들기"를 실행한다.
    /// </remarks>
    public static class PieceModelSetup
    {
        const string Root = "Assets/Art/Pieces/";
        const string ScenePath = "Assets/Scenes/ChessScene.unity";
        const float KingHeight = 1.6f;
        const int MaxTextureSize = 1024;
        const float Smoothness = 0.68f;        // 반질반질한 돌 느낌
        const float EmissionStrength = 1f;     // 재질에 넣는 기본 발광 배율. 실제 색·밝기는 씬의 PieceGlow가 덮어쓴다
        const float EmissionMaskGain = 2.2f;   // 흑 룬 마스크 배율. 룬 가장자리의 흐린 픽셀까지 끝까지 밝게
        const int GlyphRadiusPer512 = 6;        // 백 룬 글자를 가를 때 주변으로 보는 반경 (512px 텍스처 기준). 띠 위 글자용
        const int GlyphWideRadiusPer512 = 12;   // 대리석 위 글자용 (굵은 글자 속까지 차도록 넓게)
        const int EmissionDilate = 3;           // 장식 발광을 UV 이음매 바깥으로 몇 픽셀 넓힐지
        static readonly Color WhiteGlow = new Color32(0xFF, 0xC8, 0x5A, 0xFF);   // 백: 금색 #FFC85A
        static readonly Color BlackGlow = new Color32(0x00, 0xFF, 0xFE, 0xFF);   // 흑: 시안
        // 머리 장식이 시작되는 높이 (기물 높이 대비). 미리보기로 확인해 맞춘다.
        const float OrnamentKing = 0.80f, OrnamentQueen = 0.86f, OrnamentBishop = 0.86f;
        const float OrnamentIslandShare = 0.2f;   // UV 조각 면적의 이만큼이 장식 높이에 걸리면 조각 전체를 장식으로
        const float OrnamentKnightH = 0.70f, OrnamentKnightZ = 0.12f;   // 나이트 뿔: 이 높이 위 + 정면 쪽
        // 장식 안에서 "빛으로 그려진" 부분의 밝기(휘도) 문턱: 아래값부터 켜지기 시작해 윗값에서 다 켜진다
        static readonly Vector2 PaintedWhiteLum = new Vector2(0.72f, 0.88f);
        static readonly Vector2 PaintedBlackLum = new Vector2(0.55f, 0.82f);
        static readonly Vector2 PaintedBishopLum = new Vector2(0.60f, 0.70f);   // 백 비숍 별: #FDB40E까지 다 켜지게
        static readonly Vector2 KnightStripeSat = new Vector2(0.45f, 0.65f);   // 백 나이트 뿔의 주황 줄·글자 채도 문턱

        static readonly (string type, float ratio)[] Pieces =
        {
            ("King", 1f), ("Queen", 0.9f), ("Bishop", 0.78f), ("Knight", 0.68f), ("Rook", 0.6f), ("Pawn", 0.53f),
        };

        /// <summary>정면이 +Z가 되도록 주는 Y 회전 (폴더 이름 → 도). 미리보기로 확인해 정한다.</summary>
        static float Yaw(string folder)
        {
            switch (folder)
            {
                case "Knight_Black":
                case "Knight_White": return -90f;   // Meshy 나이트는 얼굴이 +X
                default: return 0f;
            }
        }

        [MenuItem("WizardChess/아트/기물 프리팹 다시 만들기")]
        public static void Run()
        {
            // 열린 씬에 저장 안 한 수정이 있으면 먼저 물어본다. 취소하면 아무것도 바꾸지 않는다
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var view = Object.FindAnyObjectByType<WizardChess.BoardView>();
            var so = new SerializedObject(view);

            foreach (var color in new[] { "White", "Black" })
                foreach (var (type, ratio) in Pieces)
                {
                    string folder = type + "_" + color;
                    var prefab = Build(folder, KingHeight * ratio);
                    if (prefab == null) continue;
                    string field = (color == "White" ? "whitePiecePrefabs." : "blackPiecePrefabs.") + type.ToLowerInvariant();
                    so.FindProperty(field).objectReferenceValue = prefab;
                }

            so.FindProperty("blackMaterialForSharedPrefabs").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
            // 발광 색·밝기는 BoardView 오브젝트의 PieceGlow에서 플레이 중에 조절한다
            var glow = view.GetComponent<WizardChess.Environment.PieceGlow>();
            if (glow == null) glow = view.gameObject.AddComponent<WizardChess.Environment.PieceGlow>();
            var glowSo = new SerializedObject(glow);
            // 번짐 셰이더는 숨은 셰이더라 씬에서 참조해야 빌드에 들어간다
            glowSo.FindProperty("blurShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/PieceGlowBlur.shader");
            glowSo.FindProperty("whiteColor").colorValue = WhiteGlow;
            glowSo.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EnsureEmission();
            Debug.Log("[기물 설정] 끝");
        }

        /// <summary>
        /// 기물 재질의 발광(_EMISSION 키워드 + Baked 발광 GI 플래그)을 확인하고 빠졌으면 다시 켜서 저장한다.
        /// </summary>
        [MenuItem("WizardChess/아트/기물 발광 켜기")]
        public static void EnsureEmission()
        {
            int fixedCount = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Root.TrimEnd('/') }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat == null || mat.GetTexture("_EmissionMap") == null) continue;
                bool hasNormal = mat.GetTexture("_BumpMap") != null;
                if (mat.IsKeywordEnabled("_EMISSION") && mat.IsKeywordEnabled("_NORMALMAP") == hasNormal
                    && mat.globalIlluminationFlags == MaterialGlobalIlluminationFlags.BakedEmissive) continue;
                mat.EnableKeyword("_EMISSION");
                if (hasNormal) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssetIfDirty(mat);
                fixedCount++;
            }
            Debug.Log("[기물 설정] 발광 키워드 다시 켠 재질: " + fixedCount);
        }

        static GameObject Build(string folder, float height)
        {
            string dir = Root + folder + "/";
            if (!AssetDatabase.IsValidFolder(Root + folder)) { Debug.LogWarning("[기물 설정] 폴더 없음: " + folder); return null; }

            string fbx = null, baseMap = null, normalMap = null;
            foreach (var path in Directory.GetFiles(dir))
            {
                string p = path.Replace('\\', '/');
                if (p.EndsWith(".meta")) continue;
                if (p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) fbx = p;
                else if (p.EndsWith("_texture.png")) baseMap = p;
                else if (p.EndsWith("_normal.png")) normalMap = p;
            }
            if (fbx == null || baseMap == null) { Debug.LogWarning("[기물 설정] fbx 또는 텍스처 없음: " + folder); return null; }

            SetupTexture(baseMap, false);
            if (normalMap != null) SetupTexture(normalMap, true);

            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.SaveAndReimport();

            string matPath = dir + folder + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseMap));
            if (normalMap != null)
            {
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalMap));
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.SetTexture("_BumpMap", null);
                mat.DisableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", Smoothness);


            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var root = new GameObject(folder);
            var child = (GameObject)PrefabUtility.InstantiatePrefab(model);
            child.transform.SetParent(root.transform, false);
            child.transform.localRotation = Quaternion.Euler(0f, Yaw(folder), 0f) * child.transform.localRotation;
            foreach (var r in child.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;

            Bounds b = BoundsOf(root);
            float scale = height / b.size.y;
            child.transform.localScale *= scale;
            b = BoundsOf(root);
            // 바닥 중앙을 원점에 (BoardView도 보정하지만 프리팹 자체를 깔끔하게)
            child.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = BoundsOf(root);

            int tris = 0;
            foreach (var mf in child.GetComponentsInChildren<MeshFilter>()) tris += mf.sharedMesh.triangles.Length / 3;
            Debug.Log("[기물 설정] " + folder + ": 삼각형 " + tris + ", 크기 " + b.size.ToString("0.00") + " (칸=1)");

            // 룬(진영 색 계열 무늬)과 머리 장식(십자가·별·뿔)의 빛나는 부분만 진영 색으로 빛나게
            bool white = folder.EndsWith("_White");
            string emissionPath = MakeEmissionMap(baseMap, root, folder.Split('_')[0], white, b.size.y);
            mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(emissionPath));
            mat.SetColor("_EmissionColor", (white ? WhiteGlow : BlackGlow) * EmissionStrength);
            mat.EnableKeyword("_EMISSION");
            // URP는 재질을 검사할 때 GI 플래그에 Emissive가 없으면 _EMISSION을 끈다 (BaseShaderGUI.SetMaterialKeywords).
            // 라이트맵은 굽지 않으므로 Baked로 둬도 비용은 없다
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(mat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, dir + folder + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>
        /// 발광 맵(흑백 마스크)을 만든다. 같은 폴더에 *_emission.png로 저장하고, 색은 재질의 Emission Color로 준다.
        /// 1) 색: 백은 금빛(주황~노랑), 흑은 시안~파랑 계열의 진하고 밝은 픽셀(룬 무늬)
        /// 2) 장식: 킹 십자가·퀸/비숍 별·나이트 뿔 조각 안에서 텍스처에 빛으로 그려진 부분만 (PaintedGlow)
        /// </summary>
        static string MakeEmissionMap(string baseMapPath, GameObject root, string type, bool white, float height)
        {
            string outPath = baseMapPath.Replace("_texture.png", "_emission.png");
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(baseMapPath));
            int w = src.width, h = src.height;
            var px = src.GetPixels32();
            var mask = new float[px.Length];

            if (white) WhiteGlyphMask(px, w, h, mask);
            else
                for (int i = 0; i < px.Length; i++)
                {
                    Color.RGBToHSV(px[i], out float hue, out float s, out float v);
                    float m = Band(hue, 0.42f, 0.62f, 0.04f) * Mathf.Clamp01((s - 0.35f) / 0.2f) * Mathf.Clamp01((v - 0.35f) / 0.25f);
                    mask[i] = Mathf.Clamp01(m * EmissionMaskGain);
                }

            var ornament = new float[px.Length];
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                var uv = mesh.uv;
                var vs = mesh.vertices;
                var tr = mesh.triangles;
                var m = mf.transform.localToWorldMatrix;
                var pos = new Vector3[vs.Length];
                for (int i = 0; i < vs.Length; i++) pos[i] = m.MultiplyPoint3x4(vs[i]);
                // 장식(별·십자가·뿔)은 텍스처에서 따로 펼쳐진 UV 조각이다. 조각 면적의 일부라도 장식 높이에 걸리면 그 조각 전체를
                // 장식 영역으로 본다 (높이로만 자르면 별 아래쪽처럼 기준 아래로 내려간 부분이 빠진다)
                int[] island = UvIslands(tr, uv, vs.Length);
                var above = new Dictionary<int, float>(); var total = new Dictionary<int, float>();
                for (int t = 0; t < tr.Length; t += 3)
                {
                    Vector3 a = pos[tr[t]], b = pos[tr[t + 1]], c = pos[tr[t + 2]];
                    float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                    Vector3 mid = (a + b + c) / 3f;
                    int id = island[tr[t]];
                    total.TryGetValue(id, out float tt); total[id] = tt + area;
                    above.TryGetValue(id, out float aa); above[id] = aa + area * OrnamentWeight(type, mid.y / height, mid.z / height);
                }
                for (int t = 0; t < tr.Length; t += 3)
                {
                    int id = island[tr[t]];
                    bool whole = total[id] > 0f && above[id] / total[id] >= OrnamentIslandShare;
                    RasterOrnament(tr[t], tr[t + 1], tr[t + 2], uv, pos, w, h, ornament, whole ? null : type, height);
                }
            }
            // 장식 조각은 "어디를 볼지"만 정한다. 실제로 빛나는 건 텍스처에 빛으로 그려진 부분 (별 중심의 섬광, 크리스털의 밝은 면 등)
            // 장식 조각 안에서는 룬 마스크를 쓰지 않는다 (흑 크리스털은 통째로 시안이라 룬 색 판정에 다 걸린다)
            // 끄는 범위는 조각 가장자리 바깥까지 조금 넓힌다 (안 그러면 이음매 픽셀이 윤곽선처럼 남는다)
            var painted = PaintedGlow(px, w, h, white, type);
            var ornamentWide = (float[])ornament.Clone();
            Dilate(ornamentWide, w, h, EmissionDilate + 3);
            for (int i = 0; i < px.Length; i++)
            {
                mask[i] *= 1f - ornamentWide[i];
                ornament[i] *= painted[i];
            }
            Dilate(ornament, w, h, EmissionDilate);   // UV 이음매 바깥으로 살짝 넓혀 경계가 끊기지 않게
            if (white) Dilate(mask, w, h, 1);   // 가는 글자 획을 한 픽셀 두껍게

            var dst = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                byte g = (byte)(Mathf.Clamp01(Mathf.Max(mask[i], ornament[i])) * 255f);
                dst[i] = new Color32(g, g, g, 255);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.SetPixels32(dst);
            tex.Apply();
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Object.DestroyImmediate(src);
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(outPath);
            SetupTexture(outPath, false);
            return outPath;
        }

        /// <summary>머리 장식 판정. 높이는 0(바닥)~1(꼭대기), z는 정면(+Z) 방향 거리를 기물 높이로 나눈 값.</summary>
        /// <summary>UV 조각 번호 (삼각형이 공유하는 정점·같은 UV 좌표로 이어진 묶음). 정점마다 조각 번호를 돌려준다</summary>
        static int[] UvIslands(int[] tr, Vector2[] uv, int vertexCount)
        {
            var parent = new int[vertexCount];
            for (int i = 0; i < vertexCount; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int x, int y) { x = Find(x); y = Find(y); if (x != y) parent[x] = y; }

            for (int t = 0; t < tr.Length; t += 3) { Union(tr[t], tr[t + 1]); Union(tr[t], tr[t + 2]); }
            // 위치만 다르고 UV가 같은 정점(법선 분리 등)도 같은 조각으로
            var byUv = new Dictionary<long, int>();
            for (int i = 0; i < vertexCount; i++)
            {
                long key = ((long)Mathf.RoundToInt(uv[i].x * 65536f) << 32) ^ (uint)Mathf.RoundToInt(uv[i].y * 65536f);
                if (byUv.TryGetValue(key, out int j)) Union(i, j); else byUv[key] = i;
            }
            var island = new int[vertexCount];
            for (int i = 0; i < vertexCount; i++) island[i] = Find(i);
            return island;
        }

        static float OrnamentWeight(string type, float hn, float zn)
        {
            switch (type)
            {
                case "King": return Mathf.Clamp01((hn - OrnamentKing) / 0.03f);
                case "Queen": return Mathf.Clamp01((hn - OrnamentQueen) / 0.03f);
                case "Bishop": return Mathf.Clamp01((hn - OrnamentBishop) / 0.03f);
                case "Knight": return Mathf.Clamp01((hn - OrnamentKnightH) / 0.03f) * Mathf.Clamp01((zn - OrnamentKnightZ) / 0.03f);
                default: return 0f;
            }
        }

        static void RasterOrnament(int a, int b, int c, Vector2[] uv, Vector3[] pos, int w, int h, float[] o, string type, float height)
        {
            Vector2 p0 = new Vector2(uv[a].x * w, uv[a].y * h), p1 = new Vector2(uv[b].x * w, uv[b].y * h), p2 = new Vector2(uv[c].x * w, uv[c].y * h);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x))));
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y))));
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y))));
            float area = (p1.x - p0.x) * (p2.y - p0.y) - (p2.x - p0.x) * (p1.y - p0.y);
            if (Mathf.Abs(area) < 1e-6f) return;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w0 = ((p1.x - px) * (p2.y - py) - (p2.x - px) * (p1.y - py)) / area;
                    float w1 = ((p2.x - px) * (p0.y - py) - (p0.x - px) * (p2.y - py)) / area;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -0.01f || w1 < -0.01f || w2 < -0.01f) continue;
                    Vector3 p = pos[a] * w0 + pos[b] * w1 + pos[c] * w2;
                    float k = type == null ? 1f : OrnamentWeight(type, p.y / height, p.z / height);   // type null: 조각 전체가 장식
                    int i = y * w + x;
                    if (k > o[i]) o[i] = k;
                }
        }

        /// <summary>
        /// 텍스처에 빛으로 그려진 부분 (0~1).
        /// 백: 노란~흰 섬광 (금색 바탕보다 밝고 노란 쪽). 대리석(연분홍)과 금색 바탕은 빠진다.
        ///     가장자리의 가는 반사광 선은 열림(최소→최대 필터)으로 지운다.
        /// 흑: 밝은 시안 (어두운 회청색 바탕은 빠지고, 크리스털 가운데처럼 밝을수록 세게).
        /// 백 나이트 뿔: 주황 줄과 주황 룬 글자 (섬광이 아니라 무늬가 빛나는 부분).
        /// </summary>
        static float[] PaintedGlow(Color32[] px, int w, int h, bool white, string type)
        {
            var g = new float[px.Length];
            // 백 비숍 별은 노란 섬광(#FFFF45)뿐 아니라 그 둘레의 진한 금빛(#FDB40E, 휘도 0.72)까지 빛으로 그려져 있다
            Vector2 whiteLum = type == "Bishop" ? PaintedBishopLum : PaintedWhiteLum;
            if (white && type == "Knight")
            {
                // 백 나이트 뿔: 대리석 위의 주황 줄과 주황 룬 글자. 연한 주황 실금은 채도가 모자라 빠진다
                for (int i = 0; i < px.Length; i++)
                {
                    Color.RGBToHSV(px[i], out float hue, out float sat, out float val);
                    g[i] = Band(hue, 0.02f, 0.12f, 0.03f) * Ramp(sat, KnightStripeSat.x, KnightStripeSat.y) * Ramp(val, 0.5f, 0.7f);
                }
                Dilate(g, w, h, 1);   // 가는 획을 한 픽셀 두껍게
                return g;
            }
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                if (white)
                    g[i] = Ramp(lum, whiteLum.x, whiteLum.y)
                         * Mathf.Max(Ramp(c.g - c.b, 0.25f, 0.40f), Ramp(lum, 0.95f, 0.99f));   // 노란 섬광, 또는 하얗게 탄 중심
                else
                    g[i] = Ramp(lum, PaintedBlackLum.x, PaintedBlackLum.y)
                         * Mathf.Max(Ramp(c.b - c.r, 0.25f, 0.40f), Ramp(lum, 0.90f, 0.97f));   // 시안, 또는 하얗게 탄 중심
            }
            if (white)
            {
                int r = Mathf.Max(1, Mathf.RoundToInt(3f * w / 2048f));
                g = MaxFilter(MinFilter(g, w, h, r), w, h, r);
            }
            return g;
        }

        internal static float Ramp(float x, float lo, float hi) => Mathf.Clamp01((x - lo) / (hi - lo));

        internal static float[] MinFilter(float[] a, int w, int h, int r) => BoxFilter(a, w, h, r, true);
        internal static float[] MaxFilter(float[] a, int w, int h, int r) => BoxFilter(a, w, h, r, false);

        /// <summary>정사각 최소/최대 필터 (가로·세로 두 번)</summary>
        static float[] BoxFilter(float[] a, int w, int h, int r, bool min)
        {
            var tmp = new float[a.Length];
            var outp = new float[a.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = a[y * w + x];
                    for (int k = Mathf.Max(0, x - r); k <= Mathf.Min(w - 1, x + r); k++)
                        v = min ? Mathf.Min(v, a[y * w + k]) : Mathf.Max(v, a[y * w + k]);
                    tmp[y * w + x] = v;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = tmp[y * w + x];
                    for (int k = Mathf.Max(0, y - r); k <= Mathf.Min(h - 1, y + r); k++)
                        v = min ? Mathf.Min(v, tmp[k * w + x]) : Mathf.Max(v, tmp[k * w + x]);
                    outp[y * w + x] = v;
                }
            return outp;
        }

        internal static void Dilate(float[] m, int w, int h, int r)
        {
            for (int pass = 0; pass < r; pass++)
            {
                var copy = (float[])m.Clone();
                for (int y = 1; y < h - 1; y++)
                    for (int x = 1; x < w - 1; x++)
                    {
                        int i = y * w + x;
                        if (copy[i] > 0f) continue;
                        float k = Mathf.Max(Mathf.Max(copy[i - 1], copy[i + 1]), Mathf.Max(copy[i - w], copy[i + w]));
                        if (k > 0f) m[i] = k;
                    }
            }
        }

        /// <summary>색상(0~1, 고리형)이 [lo, hi] 안이면 1, 바깥으로 soft만큼 부드럽게 0</summary>
        /// <summary>
        /// 백 룬 글자 마스크. 기물마다 글자 모양이 달라서(킹·퀸: 주황 띠 위 밝은 노란 글자, 나머지: 베이지 대리석 위 주황 글자)
        /// 색 하나로 자르지 않고 "주변보다 튀는" 픽셀을 잡는다. 주변 평균은 UV 바깥(검은 배경)을 빼고 낸다.
        /// </summary>
        internal static void WhiteGlyphMask(Color32[] px, int w, int h, float[] mask)
        {
            int n = px.Length;
            var hue = new float[n]; var sat = new float[n]; var val = new float[n]; var lum = new float[n]; var valid = new float[n];
            for (int i = 0; i < n; i++)
            {
                Color c = px[i];
                Color.RGBToHSV(c, out hue[i], out sat[i], out val[i]);
                lum[i] = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                valid[i] = val[i] >= 0.15f ? 1f : 0f;
            }
            int r = Mathf.Max(2, w * GlyphRadiusPer512 / 512);        // 띠 위 글자: 좁게 봐야 띠 전체가 안 잡힌다
            int rWide = Mathf.Max(4, w * GlyphWideRadiusPer512 / 512); // 대리석 위 글자: 넓게 봐야 굵은 글자 속까지 찬다
            var cnt = Integral(valid, w, h, null);
            var sumS = Integral(sat, w, h, valid);
            var sumL = Integral(lum, w, h, valid);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (valid[i] == 0f) continue;
                    int x0 = Mathf.Max(0, x - r), x1 = Mathf.Min(w, x + r + 1), y0 = Mathf.Max(0, y - r), y1 = Mathf.Min(h, y + r + 1);
                    double c = BoxSum(cnt, w, x0, x1, y0, y1);
                    float dl = lum[i] - (float)(BoxSum(sumL, w, x0, x1, y0, y1) / c);
                    int wx0 = Mathf.Max(0, x - rWide), wx1 = Mathf.Min(w, x + rWide + 1), wy0 = Mathf.Max(0, y - rWide), wy1 = Mathf.Min(h, y + rWide + 1);
                    float ds = sat[i] - (float)(BoxSum(sumS, w, wx0, wx1, wy0, wy1) / BoxSum(cnt, w, wx0, wx1, wy0, wy1));
                    // 대리석 위 선명한 주황 글자. 실금(연한 주황)은 채도·밝기가 모자라 빠진다
                    float onMarble = Mathf.Clamp01((ds - 0.15f) / 0.1f) * Mathf.Clamp01((sat[i] - 0.55f) / 0.1f) * Mathf.Clamp01((val[i] - 0.72f) / 0.1f);
                    float onBand = Mathf.Clamp01((dl - 0.05f) / 0.08f) * Mathf.Clamp01((sat[i] - 0.3f) / 0.1f);       // 주황 띠 위 밝은 노란 글자
                    mask[i] = Band(hue[i], 0.04f, 0.18f, 0.03f) * Mathf.Max(onMarble, onBand);
                }
        }

        internal static double[] Integral(float[] a, int w, int h, float[] weight)
        {
            var I = new double[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                double row = 0;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    row += weight == null ? a[i] : a[i] * weight[i];
                    I[(y + 1) * (w + 1) + x + 1] = I[y * (w + 1) + x + 1] + row;
                }
            }
            return I;
        }

        internal static double BoxSum(double[] I, int w, int x0, int x1, int y0, int y1)
        {
            int s = w + 1;
            return I[y1 * s + x1] - I[y0 * s + x1] - I[y1 * s + x0] + I[y0 * s + x0];
        }

        internal static float Band(float hue, float lo, float hi, float soft)
        {
            float d = hue < lo ? Mathf.Min(lo - hue, hue + 1f - hi) : hue > hi ? Mathf.Min(hue - hi, lo + 1f - hue) : 0f;
            return Mathf.Clamp01(1f - d / soft);
        }

        static void SetupTexture(string path, bool normal)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.maxTextureSize = MaxTextureSize;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.SaveAndReimport();
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ───────────── 확인용 미리보기 ─────────────

        [MenuItem("WizardChess/아트/기물 미리보기 찍기")]
        static void Lineup()
        {
            var go = new GameObject("PieceLineup");
            int i = 0;
            foreach (var color in new[] { "Black", "White" })
            {
                int j = 0;
                foreach (var (type, _) in Pieces)
                {
                    string folder = type + "_" + color;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + folder + "/" + folder + ".prefab");
                    if (prefab != null)
                    {
                        var p = (GameObject)PrefabUtility.InstantiatePrefab(prefab, go.transform);
                        p.transform.localPosition = new Vector3(j * 1.2f, 0f, i * 2.5f);
                        // 정면(+Z)이 카메라(-Z) 쪽을 보게
                        p.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    }
                    j++;
                }
                i++;
            }
            // 발광이 잘 보이게 조명을 잠시 어둡게
            var oldMode = RenderSettings.ambientMode;
            var oldAmbient = RenderSettings.ambientLight;
            var sceneLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            var oldIntensity = new float[sceneLights.Length];
            for (int k = 0; k < sceneLights.Length; k++) { oldIntensity[k] = sceneLights[k].intensity; sceneLights[k].intensity *= 0.25f; }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.12f, 0.12f, 0.15f);
            var lightGo = new GameObject("LineupLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 0.3f;
            lightGo.transform.rotation = Quaternion.Euler(35f, 20f, 0f);

            var camGo = new GameObject("LineupCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.06f, 0.08f);
            cam.fieldOfView = 35f;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            Vector3 center = new Vector3(3f, 0.8f, 1.25f);
            var shots = new (string n, Vector3 pos)[] { ("front", new Vector3(3f, 3.5f, -9f)), ("side", new Vector3(-8f, 2.5f, 1.25f)) };
            Directory.CreateDirectory("Temp/PieceLineup");
            foreach (var s in shots)
            {
                cam.transform.position = s.pos;
                cam.transform.LookAt(center);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                tex.Apply();
                File.WriteAllBytes("Temp/PieceLineup/" + s.n + ".png", tex.EncodeToPNG());
            }
            RenderTexture.active = null;
            for (int k = 0; k < sceneLights.Length; k++) sceneLights[k].intensity = oldIntensity[k];
            RenderSettings.ambientMode = oldMode;
            RenderSettings.ambientLight = oldAmbient;
            Object.DestroyImmediate(go); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo); rt.Release();
            Debug.Log("[기물 설정] 미리보기 저장: Temp/PieceLineup");
        }
    }
}
