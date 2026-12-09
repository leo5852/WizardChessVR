using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using WizardChess.Core;
using WizardChess.Player;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// Assets/Art/Weapons/(무기)_(색)/ 의 Meshy fbx·텍스처로 무기 프리팹을 만들고 Resources/WizardChess/WeaponLibrary에 연결한다.
    /// </summary>
    /// <remarks>
    /// <para>프리팹 규칙(WeaponFactory·PlayerBoarding이 기대하는 모양): 실제 크기(m), 손잡이가 원점, 날 끝이 +Z,
    /// 자식 "Tip" = 날 끝(포인터가 나가는 곳). 활은 "BowTop"·"BowBottom" = 시위 양 끝(BowString이 당긴다).</para>
    /// <para>Meshy 원본은 세로(+Y)로 서 있고 높이가 기획 길이다. 장검만 옆으로 누운 채 높이를 맞춰 16m로 커져 있어서,
    /// 가장 긴 축을 세워 길이를 다시 맞춘다. 위·아래 어느 쪽이 날 끝인지와 손잡이 높이는 미리보기로 확인해 정했다.</para>
    /// <para>활 모델에 붙은 시위는 BowString이 그리는 시위와 겹치므로 메쉬에서 빼서 같은 폴더에 *_NoString.asset으로 저장한다.</para>
    /// <para>무기 에셋을 다시 받으면 메뉴 "WizardChess/아트/무기 프리팹 다시 만들기"를 실행한다.</para>
    /// </remarks>
    public static class WeaponModelSetup
    {
        const string Root = "Assets/Art/Weapons/";
        const string LibraryPath = "Assets/Resources/" + WeaponLibrary.ResourcePath + ".asset";
        const int MaxTextureSize = 1024;
        const float Smoothness = 0.5f;
        // 발광: 기물(PieceModelSetup)과 같은 색·방식. 실제 색·밝기·번짐은 씬의 PieceGlow가 덮어쓴다
        static readonly Color WhiteGlow = new Color32(0xFF, 0xC8, 0x5A, 0xFF);   // 백: 금색
        static readonly Color BlackGlow = new Color32(0x00, 0xFF, 0xFE, 0xFF);   // 흑: 시안
        const float EmissionStrength = 1f;
        const float BlackMaskGain = 2.2f;   // 흑 룬 가장자리의 흐린 픽셀까지 끝까지 밝게
        const int EmissionWorkSize = 2048;  // 발광 맵을 만들 때 원본이 이보다 크면 줄여서 계산 (가져올 때 어차피 1024)

        /// <summary>
        /// 무기별 설정 (세운 모습 기준, 바닥 y=0).
        /// length: 기획 길이(m). tipUp: 날 끝이 위쪽인지. grip: 바닥에서 손잡이(쥐는 곳 가운데)까지 높이(m).
        /// roll: 날 끝 축으로 돌리는 각도 — 지팡이 머리·셉터 장식이 위(+Y)를 보게.
        /// </summary>
        struct Spec { public string name; public PieceType type; public float length, grip, roll; public bool tipUp; }

        static readonly Spec[] Specs =
        {
            // 셉터 50cm, 가운데보다 조금 아래를 쥔다 (기획 #5)
            new Spec { name = "King", type = PieceType.King, length = 0.5f, grip = 0.18f, tipUp = true },
            // 장검 90cm, 손잡이(감긴 부분 0.05~0.21) 가운데를 쥔다
            new Spec { name = "Queen", type = PieceType.Queen, length = 0.9f, grip = 0.13f, tipUp = true },
            // 지팡이 90cm, 가운데쯤. 구부러진 머리가 위를 보게 90° 돌린다
            new Spec { name = "Bishop", type = PieceType.Bishop, length = 0.9f, grip = 0.42f, tipUp = true, roll = 90f },
            // 창 90cm, 원본은 창끝이 아래. 손 보호판 바로 뒤 손잡이(0.62~0.74)를 쥔다
            new Spec { name = "Knight", type = PieceType.Knight, length = 0.9f, grip = 0.68f, tipUp = false },
            // 화살 40cm, 촉이 아래. 지금은 쓰지 않음(기획 #5: 화살 없이 빛줄기). 원점은 시위에 거는 끝
            new Spec { name = "Arrow", type = PieceType.None, length = 0.4f, grip = 0.4f, tipUp = false },
        };

        [MenuItem("WizardChess/아트/무기 프리팹 다시 만들기")]
        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(Root.TrimEnd('/')))
            {
                Debug.LogWarning("[무기 설정] " + Root + " 이 없습니다. 무기 fbx·텍스처는 LFS라 git lfs pull로 받았는지 확인하세요");
                return;
            }

            var library = AssetDatabase.LoadAssetAtPath<WeaponLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<WeaponLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            foreach (string color in new[] { "White", "Black" })
            {
                PieceWeaponSet set = color == "White" ? library.white : library.black;
                foreach (var spec in Specs)
                {
                    GameObject prefab = BuildStraight(spec, spec.name + "_" + color);
                    if (spec.type == PieceType.None) { if (color == "White") library.whiteArrow = prefab; else library.blackArrow = prefab; }
                    else Assign(set, spec.type, prefab);
                }
                set.rook = BuildBow("Rook_" + color);
            }

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            foreach (string color in new[] { "White", "Black" })
                AssetDatabase.ImportAsset(Root + "Rook_" + color + "/Rook_" + color + ".prefab", ImportAssetOptions.ForceUpdate);
            Debug.Log("[무기 설정] 무기 프리팹 " + (Specs.Length + 1) * 2 + "개를 만들어 " + LibraryPath + "에 연결했습니다");
        }

        static void Assign(PieceWeaponSet set, PieceType type, GameObject prefab)
        {
            switch (type)
            {
                case PieceType.King: set.king = prefab; break;
                case PieceType.Queen: set.queen = prefab; break;
                case PieceType.Bishop: set.bishop = prefab; break;
                case PieceType.Knight: set.knight = prefab; break;
            }
        }

        // ───────────────────────── 막대 모양 (셉터·장검·지팡이·창·화살) ─────────────────────────

        static GameObject BuildStraight(Spec spec, string folder)
        {
            GameObject upright = LoadUpright(folder, spec.length, null);
            if (upright == null) return null;

            // 손잡이 높이에서 대의 가운데를 원점 축으로 (지팡이처럼 머리가 한쪽으로 휜 무기는 전체 폭 가운데가 대에서 비켜난다)
            Vector3 shaft = ShaftCenter(upright, spec.grip);
            upright.transform.position -= new Vector3(shaft.x, 0f, shaft.z);

            var root = new GameObject(folder);
            upright.transform.SetParent(root.transform, true);
            // 날 끝 방향(위 또는 아래)을 +Z로, 손잡이를 원점으로
            Quaternion r = Quaternion.AngleAxis(spec.roll, Vector3.forward) * (spec.tipUp ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(-90f, 0f, 0f));
            upright.transform.localRotation = r;
            upright.transform.localPosition = -(r * new Vector3(0f, spec.grip, 0f));

            float tip = spec.tipUp ? spec.length - spec.grip : spec.grip;
            Marker(root, "Tip", new Vector3(0f, 0f, tip));
            return Save(root, folder);
        }

        // ───────────────────────── 활 ─────────────────────────

        /// <summary>
        /// 활: 원본은 세로로 서 있고 시위가 -X, 손잡이(활 몸통)가 +X 쪽. 화살이 나가는 +X를 +Z로 돌리고 몸통 가운데를 원점에 둔다.
        /// </summary>
        static GameObject BuildBow(string folder)
        {
            Vector3 stringTop = Vector3.zero, stringBottom = Vector3.zero;
            float gripX = 0f;
            GameObject upright = LoadUpright(folder, 0.9f, mf =>
            {
                // 시위(얇고 곧은 세로선) 삼각형을 뺀 메쉬를 만들고, 시위 양 끝과 몸통 위치를 잰다
                RemoveString(mf, out stringTop, out stringBottom, out gripX);
            });
            if (upright == null) return null;

            var root = new GameObject(folder);
            upright.transform.SetParent(root.transform, true);
            Quaternion r = Quaternion.Euler(0f, -90f, 0f);   // +X → +Z
            Vector3 grip = new Vector3(gripX, 0.45f, 0f);
            upright.transform.localRotation = r;
            upright.transform.localPosition = -(r * grip);

            Marker(root, "BowTop", r * (stringTop - grip));
            Marker(root, "BowBottom", r * (stringBottom - grip));
            Marker(root, "Tip", new Vector3(0f, 0f, 0.08f));
            return Save(root, folder);
        }

        /// <summary>시위 삼각형(세 점 모두 시위 선 위이고, 길게 늘어난 띠이거나 활 끝 10cm 밖)을 뺀 메쉬로 바꾼다</summary>
        static void RemoveString(MeshFilter mf, out Vector3 top, out Vector3 bottom, out float gripX)
        {
            Mesh src = mf.sharedMesh;
            Transform t = mf.transform;
            Vector3[] v = src.vertices;
            var w = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) w[i] = t.TransformPoint(v[i]);   // 세운 모습 기준 (y 0~0.9)

            float minX = float.MaxValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in w) { minX = Mathf.Min(minX, p.x); minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            top = new Vector3(minX, minY, 0f); bottom = new Vector3(minX, maxY, 0f);
            float gMin = float.MaxValue, gMax = float.MinValue;
            foreach (var p in w)
            {
                if (p.x < minX + 0.015f) { if (p.y > top.y) top = p; if (p.y < bottom.y) bottom = p; }
                if (Mathf.Abs(p.y - (minY + maxY) * 0.5f) < 0.05f && p.x > minX + 0.03f) { gMin = Mathf.Min(gMin, p.x); gMax = Mathf.Max(gMax, p.x); }
            }
            gripX = gMin <= gMax ? (gMin + gMax) * 0.5f : 0f;

            // 시위 선 위의 점: 몸통 반대쪽 끝 2cm 안, 두께 4mm 안
            System.Func<Vector3, bool> onLine = p => p.x < minX + 0.02f && Mathf.Abs(p.z) < 0.004f;
            System.Func<Vector3, bool> mid = p => p.y > minY + 0.1f && p.y < maxY - 0.1f;
            int[] tris = src.triangles;
            var kept = new List<int>(tris.Length);
            (Vector3 min, Vector3 max) cut = (new Vector3(0f, float.MaxValue, 0f), new Vector3(0f, float.MinValue, 0f));
            int removed = 0;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = w[tris[i]], b = w[tris[i + 1]], c = w[tris[i + 2]];
                if (onLine(a) && onLine(b) && onLine(c))
                {
                    // 시위는 위아래로 길게 늘어난 띠 몇 장이다 (활 끝 부분은 짧은 삼각형이라 남는다)
                    float span = Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                    if (span > 0.1f || (mid(a) && mid(b) && mid(c)))
                    {
                        removed++;
                        foreach (var p in new[] { a, b, c })
                        {
                            if (p.y > cut.max.y) cut.max = p;
                            if (p.y < cut.min.y) cut.min = p;
                        }
                        continue;
                    }
                }
                kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
            }

            // 시위가 묶여 있던 곳(뺀 시위의 위·아래 끝 = 활 끝 고리)을 BowString이 당길 시위 양 끝으로 쓴다
            if (removed > 0) { top = cut.max; bottom = cut.min; }

            var mesh = Object.Instantiate(src);
            mesh.name = src.name + "_NoString";
            mesh.SetTriangles(kept, 0);
            mesh.RecalculateBounds();
            string dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(src)).Replace('\\', '/');
            string path = dir + "/" + Path.GetFileName(dir) + "_NoString.asset";
            // 덮어쓰기(CopySerialized)는 GPU에 올라간 예전 메쉬가 남아 화면에 안 바뀌어 보이므로 지우고 새로 만든다 (프리팹도 매번 다시 저장)
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            // 디스크에서 다시 읽은 것을 연결한다 (만든 객체를 그대로 넣으면 프리팹을 다시 열 때 참조가 비어 보이는 일이 있었다)
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            Debug.Log("[무기 설정] " + Path.GetFileName(dir) + ": 시위 삼각형 " + removed + "개 뺌, 시위 끝 " + top.ToString("F3") + " / " + bottom.ToString("F3") + ", 몸통 x=" + gripX.ToString("F3"));
        }

        // ───────────────────────── 공통 ─────────────────────────

        /// <summary>fbx를 세워(가장 긴 축 = +Y) 길이를 맞추고 바닥 중앙을 원점에 둔 오브젝트. 재질도 입힌다</summary>
        static GameObject LoadUpright(string folder, float length, System.Action<MeshFilter> editMesh)
        {
            string dir = Root + folder + "/";
            if (!AssetDatabase.IsValidFolder(Root + folder)) { Debug.LogWarning("[무기 설정] 폴더 없음: " + folder); return null; }

            string fbx = null, baseMap = null, normalMap = null;
            foreach (var path in Directory.GetFiles(dir))
            {
                string p = path.Replace('\\', '/');
                if (p.EndsWith(".meta")) continue;
                if (p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) fbx = p;
                else if (p.EndsWith("_texture.png")) baseMap = p;
                else if (p.EndsWith("_normal.png")) normalMap = p;
            }
            if (fbx == null || baseMap == null) { Debug.LogWarning("[무기 설정] fbx 또는 텍스처 없음: " + folder); return null; }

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
            if (normalMap != null) { mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalMap)); mat.EnableKeyword("_NORMALMAP"); }
            else { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", Smoothness);

            // 룬·장식의 빛나는 부분만 진영 색으로 (기물과 같은 방식)
            bool white = folder.EndsWith("_White");
            string emissionPath = MakeEmissionMap(baseMap, white);
            mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(emissionPath));
            mat.SetColor("_EmissionColor", (white ? WhiteGlow : BlackGlow) * EmissionStrength);
            mat.EnableKeyword("_EMISSION");
            // URP는 GI 플래그에 Emissive가 없으면 _EMISSION을 끈다. 라이트맵은 굽지 않으므로 비용 없음
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(mat);

            var holder = new GameObject("Model");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            model.transform.SetParent(holder.transform, false);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
            foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            // 가장 긴 축을 세운다 (장검: 옆으로 누워 X가 가장 길다)
            Bounds b = BoundsOf(holder);
            if (b.size.x > b.size.y && b.size.x >= b.size.z) model.transform.rotation = Quaternion.Euler(0f, 0f, 90f) * model.transform.rotation;
            else if (b.size.z > b.size.y) model.transform.rotation = Quaternion.Euler(90f, 0f, 0f) * model.transform.rotation;
            b = BoundsOf(holder);
            model.transform.localScale *= length / b.size.y;
            b = BoundsOf(holder);
            model.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);

            if (editMesh != null) editMesh(model.GetComponentInChildren<MeshFilter>());
            return holder;
        }

        /// <summary>높이 y 근처(±2cm) 정점들의 x·z 가운데 (세운 모습 기준)</summary>
        static Vector3 ShaftCenter(GameObject upright, float y)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var mf in upright.GetComponentsInChildren<MeshFilter>())
                foreach (var v in mf.sharedMesh.vertices)
                {
                    Vector3 p = mf.transform.TransformPoint(v);
                    if (Mathf.Abs(p.y - y) > 0.02f) continue;
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
            return minX <= maxX ? new Vector3((minX + maxX) * 0.5f, y, (minZ + maxZ) * 0.5f) : new Vector3(0f, y, 0f);
        }

        /// <summary>
        /// 발광 맵(흑백 마스크)을 *_emission.png로 만든다. 판정은 기물과 같다:
        /// 백 = 주변보다 튀는 주황·노랑 룬 글자(WhiteGlyphMask) + 빛으로 그려진 노란 섬광, 흑 = 시안 룬 + 빛으로 그려진 시안·하얗게 탄 부분.
        /// </summary>
        static string MakeEmissionMap(string baseMapPath, bool white)
        {
            string outPath = baseMapPath.Replace("_texture.png", "_emission.png");
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(baseMapPath));
            int w = src.width, h = src.height;
            Color32[] px = src.GetPixels32();
            while (w > EmissionWorkSize) { px = Half(px, w, h); w /= 2; h /= 2; }
            var mask = new float[px.Length];

            // 주변 밝기 평균 (UV 바깥 검은 배경은 뺀다). 무기는 몸통 전체가 진영 색인 경우가 많아서
            // "색이 맞다"만으로는 통째로 빛나므로, 주변보다 밝게 튀는 룬·섬광만 고른다
            int n = px.Length;
            var val = new float[n]; var lum = new float[n]; var valid = new float[n];
            for (int i = 0; i < n; i++)
            {
                Color c = px[i];
                Color.RGBToHSV(c, out _, out _, out val[i]);
                lum[i] = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                valid[i] = val[i] >= 0.05f ? 1f : 0f;
            }
            int rr = Mathf.Max(4, w * 12 / 512);
            var cnt = PieceModelSetup.Integral(valid, w, h, null);
            var sumV = PieceModelSetup.Integral(val, w, h, valid);
            System.Func<int, int, float> standOut = (x, y) =>
            {
                int x0 = Mathf.Max(0, x - rr), x1 = Mathf.Min(w, x + rr + 1), y0 = Mathf.Max(0, y - rr), y1 = Mathf.Min(h, y + rr + 1);
                double c = PieceModelSetup.BoxSum(cnt, w, x0, x1, y0, y1);
                return c > 0 ? val[y * w + x] - (float)(PieceModelSetup.BoxSum(sumV, w, x0, x1, y0, y1) / c) : 0f;
            };

            if (white)
            {
                PieceModelSetup.WhiteGlyphMask(px, w, h, mask);
                var painted = new float[n];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (valid[i] == 0f) continue;
                        Color c = px[i];
                        float glare = PieceModelSetup.Ramp(lum[i], 0.72f, 0.88f) * Mathf.Max(PieceModelSetup.Ramp(c.g - c.b, 0.25f, 0.40f), PieceModelSetup.Ramp(lum[i], 0.95f, 0.99f));
                        painted[i] = glare * PieceModelSetup.Ramp(standOut(x, y), 0.08f, 0.18f);   // 넓은 금색 면은 빼고 튀는 섬광만
                    }
                int r = Mathf.Max(1, Mathf.RoundToInt(3f * w / 2048f));
                painted = PieceModelSetup.MaxFilter(PieceModelSetup.MinFilter(painted, w, h, r), w, h, r);   // 점 같은 잡티 제거
                for (int i = 0; i < n; i++) mask[i] = Mathf.Max(mask[i], painted[i]);
                PieceModelSetup.Dilate(mask, w, h, 1);   // 가는 글자 획을 한 픽셀 두껍게
            }
            else
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (valid[i] == 0f) continue;
                        Color c = px[i];
                        Color.RGBToHSV(c, out float hue, out float s, out float v);
                        float lift = PieceModelSetup.Ramp(standOut(x, y), 0.06f, 0.16f);
                        float rune = PieceModelSetup.Band(hue, 0.42f, 0.62f, 0.04f) * Mathf.Clamp01((s - 0.35f) / 0.2f) * Mathf.Clamp01((v - 0.45f) / 0.25f) * lift;
                        float painted = PieceModelSetup.Ramp(lum[i], 0.70f, 0.90f) * Mathf.Max(PieceModelSetup.Ramp(c.b - c.r, 0.25f, 0.40f), PieceModelSetup.Ramp(lum[i], 0.90f, 0.97f)) * lift;
                        mask[i] = Mathf.Clamp01(Mathf.Max(rune * BlackMaskGain, painted));
                    }
                PieceModelSetup.Dilate(mask, w, h, 1);
            }

            var dst = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                byte g = (byte)(Mathf.Clamp01(mask[i]) * 255f);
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

        /// <summary>2×2 평균으로 절반 크기</summary>
        static Color32[] Half(Color32[] px, int w, int h)
        {
            int hw = w / 2, hh = h / 2;
            var o = new Color32[hw * hh];
            for (int y = 0; y < hh; y++)
                for (int x = 0; x < hw; x++)
                {
                    Color32 a = px[(2 * y) * w + 2 * x], b = px[(2 * y) * w + 2 * x + 1], c = px[(2 * y + 1) * w + 2 * x], d = px[(2 * y + 1) * w + 2 * x + 1];
                    o[y * hw + x] = new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), 255);
                }
            return o;
        }

        static Transform Marker(GameObject root, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            t.localPosition = local;
            return t;
        }

        static GameObject Save(GameObject root, string folder)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + folder + "/" + folder + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void SetupTexture(string path, bool normal)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) return;
            if (ti.maxTextureSize == MaxTextureSize && (ti.textureType == TextureImporterType.NormalMap) == normal) return;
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
    }
}
