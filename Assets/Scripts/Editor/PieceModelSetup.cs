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
        const float EmissionStrength = 1.3f;   // 룬 발광 세기 (HDR 꺼져 있어 1 근처가 적당)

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
            var scene = EditorSceneManager.OpenScene(ScenePath);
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
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[기물 설정] 끝");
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

            // 룬·장식처럼 채도 높고 밝은 부분만 스스로 빛나게
            string emissionPath = MakeEmissionMap(baseMap);
            mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(emissionPath));
            mat.SetColor("_EmissionColor", Color.white * EmissionStrength);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(mat);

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

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, dir + folder + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>기본 텍스처에서 채도·밝기가 높은 픽셀만 남긴 발광 맵을 만든다. 같은 폴더에 *_emission.png로 저장.</summary>
        static string MakeEmissionMap(string baseMapPath)
        {
            string outPath = baseMapPath.Replace("_texture.png", "_emission.png");
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(baseMapPath));
            var px = src.GetPixels32();
            var dst = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                Color.RGBToHSV(px[i], out _, out float s, out float v);
                // 경계를 부드럽게: 채도 0.45~0.65, 밝기 0.55~0.8 사이에서 점점 켜짐
                float k = Mathf.Clamp01((s - 0.45f) / 0.2f) * Mathf.Clamp01((v - 0.55f) / 0.25f);
                dst[i] = Color32.Lerp(new Color32(0, 0, 0, 255), px[i], k);
            }
            var tex = new Texture2D(src.width, src.height, TextureFormat.RGB24, false);
            tex.SetPixels32(dst);
            tex.Apply();
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Object.DestroyImmediate(src);
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(outPath);
            SetupTexture(outPath, false);
            return outPath;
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
                        // 흑은 BoardView처럼 180° 돌려서 백 쪽(-Z)을 보게
                        if (color == "Black") p.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    }
                    j++;
                }
                i++;
            }
            var lightGo = new GameObject("LineupLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightGo.transform.rotation = Quaternion.Euler(35f, 20f, 0f);

            var camGo = new GameObject("LineupCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.75f, 0.75f, 0.78f);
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
            Object.DestroyImmediate(go); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo); rt.Release();
            Debug.Log("[기물 설정] 미리보기 저장: Temp/PieceLineup");
        }
    }
}
