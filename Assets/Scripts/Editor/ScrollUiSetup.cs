using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using WizardChess.UI;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 메뉴 "WizardChess/아트/스크롤 UI 만들기": 양피지 스크롤(Assets/Art/UI/Scroll)과 국립박물관문화재단 클래식 글꼴(Assets/Fonts/MuseumClassic)로
    /// UI 테마(Resources/WizardChess/UiTheme)를 만든다.
    /// </summary>
    /// <remarks>
    /// <para>① 스크롤 메쉬: fbx를 정면이 -Z, 양피지 가운데가 원점이 되게 옮겨 ScrollPanel_Mesh.asset으로 저장(런타임에 정점을 옮기므로 읽기 가능).</para>
    /// <para>② 재질: URP Unlit (어두운 던전에서도 글자가 읽히게 조명을 받지 않는다).</para>
    /// <para>③ 정면 그림: 휜 캔버스(지휘 패널) 배경용 9-slice 스프라이트. 양쪽 두루마리는 테두리라 늘어나지 않는다.</para>
    /// <para>④ 글꼴: 동적 SDF(여러 장 아틀라스), 굵게는 Bold 파일을 쓰고, 없는 글자는 NotoSansKR로. TMP 기본 글꼴도 이걸로 바꾼다(게임 전체 글자).</para>
    /// </remarks>
    public static class ScrollUiSetup
    {
        const string ScrollDir = "Assets/Art/UI/Scroll/";
        const string FontDir = "Assets/Fonts/MuseumClassic/";
        const string NotoPath = "Assets/Fonts/NotoSansKR-Regular SDF.asset";
        const string ThemePath = "Assets/Resources/" + UiTheme.ResourcePath + ".asset";
        const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const int SpriteWidth = 1024;

        [MenuItem("WizardChess/아트/스크롤 UI 만들기")]
        public static void Run()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<UiTheme>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            BuildScroll(theme);
            theme.font = BuildFont("MuseumClassic-Medium");
            theme.boldFont = BuildFont("MuseumClassic-Bold");
            LinkFonts(theme.font, theme.boldFont);
            SetTmpDefault(theme.font);

            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            Debug.Log("[스크롤 UI] 테마 완성: " + ThemePath + " (두루마리 x≥" + theme.rollStartX.ToString("0.000") + ", 양피지 높이 " + theme.parchmentHeight.ToString("0.000")
                      + ", 스프라이트 두루마리 " + theme.spriteRollPixels.ToString("0") + "px)");
        }

        // ───────────────────────── 스크롤 ─────────────────────────

        static void BuildScroll(UiTheme theme)
        {
            string fbx = ScrollDir + "Scroll.fbx", tex = ScrollDir + "Scroll_texture.png";
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            if (mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importAnimation)
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.SaveAndReimport();
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(tex);
            if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; ti.SaveAndReimport(); }

            // ① 메쉬: fbx 안 좌표 → 루트 좌표, 정면(+Z)을 -Z로 돌리고 양피지 가운데를 원점에
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var inst = Object.Instantiate(model);
            var mf = inst.GetComponentInChildren<MeshFilter>();
            Mesh src = mf.sharedMesh;
            // fbx 루트에 가져오기 회전·배율이 들어 있으므로(원점에 둔) 월드 행렬을 그대로 쓴다
            inst.transform.position = Vector3.zero;
            Matrix4x4 toRoot = mf.transform.localToWorldMatrix;
            Vector3[] v = src.vertices;
            var normals = src.normals;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = toRoot.MultiplyPoint3x4(v[i]);
                v[i] = new Vector3(-p.x, p.y, -p.z);   // Y축 180°
                if (normals != null && normals.Length == v.Length)
                {
                    Vector3 n = toRoot.MultiplyVector(normals[i]).normalized;
                    normals[i] = new Vector3(-n.x, n.y, -n.z);
                }
            }
            Object.DestroyImmediate(inst);

            // 양피지 범위: 두루마리(두꺼운 부분)를 뺀 가운데의 위아래·앞면
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var p in v) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); }
            const int bins = 40;
            var zmin = new float[bins]; var zmax = new float[bins];
            for (int i = 0; i < bins; i++) { zmin[i] = float.MaxValue; zmax[i] = float.MinValue; }
            foreach (var p in v)
            {
                int b = Mathf.Min(bins - 1, (int)((p.x - minX) / (maxX - minX) * bins));
                zmin[b] = Mathf.Min(zmin[b], p.z); zmax[b] = Mathf.Max(zmax[b], p.z);
            }
            float maxThick = 0f;
            for (int i = 0; i < bins; i++) if (zmax[i] > zmin[i]) maxThick = Mathf.Max(maxThick, zmax[i] - zmin[i]);
            int left = 0, right = bins - 1;
            while (left < bins / 2 && zmax[left] - zmin[left] > maxThick * 0.4f) left++;
            while (right > bins / 2 && zmax[right] - zmin[right] > maxThick * 0.4f) right--;
            float binW = (maxX - minX) / bins;
            float c = Mathf.Min(-(minX + left * binW), minX + (right + 1) * binW);   // 가운데에서 두루마리까지, 양쪽 중 좁은 쪽

            float pMinY = float.MaxValue, pMaxY = float.MinValue, front = float.MaxValue;
            foreach (var p in v)
            {
                if (Mathf.Abs(p.x) > c * 0.8f) continue;
                pMinY = Mathf.Min(pMinY, p.y); pMaxY = Mathf.Max(pMaxY, p.y);
                if (Mathf.Abs(p.x) < c * 0.5f) front = Mathf.Min(front, p.z);
            }
            float cy = (pMinY + pMaxY) * 0.5f;
            for (int i = 0; i < v.Length; i++) v[i].y -= cy;

            var mesh = new Mesh { name = "ScrollPanel" };
            mesh.indexFormat = src.indexFormat;
            mesh.vertices = v;
            if (normals != null && normals.Length == v.Length) mesh.normals = normals;
            mesh.uv = src.uv;
            mesh.triangles = src.triangles;
            mesh.RecalculateBounds();
            string meshPath = ScrollDir + "ScrollPanel_Mesh.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);
            AssetDatabase.ImportAsset(meshPath, ImportAssetOptions.ForceUpdate);

            theme.scrollMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            theme.rollStartX = c;
            theme.parchmentHeight = pMaxY - pMinY;
            theme.frontZ = front;

            // ② 재질
            string matPath = ScrollDir + "Scroll.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex));
            mat.SetColor("_BaseColor", new Color(0.92f, 0.88f, 0.8f));   // 조명이 없으니 조금 눌러 눈부시지 않게
            mat.SetFloat("_Cull", 0f);                                   // 뒷면도 그린다
            EditorUtility.SetDirty(mat);
            theme.scrollMaterial = mat;

            // ③ 정면 그림 (휜 캔버스 배경용)
            theme.scrollSprite = RenderSprite(theme, mat, out float rollPx);
            theme.spriteRollPixels = rollPx;
        }

        static Sprite RenderSprite(UiTheme theme, Material mat, out float rollPx)
        {
            var b = theme.scrollMesh.bounds;
            int w = SpriteWidth, h = Mathf.RoundToInt(SpriteWidth * b.size.y / b.size.x);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var go = new GameObject("Scroll");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<MeshFilter>().sharedMesh = theme.scrollMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var camGo = new GameObject("Cam");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, scene);
            var cam = camGo.AddComponent<Camera>();
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = b.size.y * 0.5f;
            cam.aspect = (float)w / h;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.transform.position = new Vector3(b.center.x, b.center.y, b.min.z - 1f);   // 정면(-Z)에서
            cam.transform.rotation = Quaternion.identity;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);

            string path = ScrollDir + "Scroll_Front.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            rollPx = (b.size.x * 0.5f - theme.rollStartX) / b.size.x * w;
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.spritePixelsPerUnit = 100f;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(settings);
            ti.spriteBorder = new Vector4(rollPx, 0f, rollPx, 0f);   // 왼, 아래, 오른, 위: 두루마리만 테두리
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ───────────────────────── 글꼴 ─────────────────────────

        static TMP_FontAsset BuildFont(string name)
        {
            string path = FontDir + name + " SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) return existing;   // 이미 있으면 그대로 (동적으로 늘어난 글자를 지우지 않게)

            var font = AssetDatabase.LoadAssetAtPath<Font>(FontDir + name + ".ttf");
            if (font == null) { Debug.LogWarning("[스크롤 UI] 글꼴 파일 없음: " + name); return null; }
            // 동적: 쓰는 글자만 그때그때 아틀라스에 넣는다. 한글 전부(2350자)를 미리 구우면 아틀라스가 너무 많아진다
            var asset = TMP_FontAsset.CreateFontAsset(font, 72, 7, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            asset.name = name + " SDF";
            AssetDatabase.CreateAsset(asset, path);
            asset.atlasTextures[0].name = name + " SDF Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = name + " SDF Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            // 자주 쓰는 글자는 미리 넣어 둔다 (첫 표시 때 끊김을 줄인다)
            asset.TryAddCharacters("0123456789abcdefghABCDEFGH가나다라마바사아자차카타파하 .,:!?()·-—→");
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        /// <summary>굵게(Bold 스타일)는 Bold 파일로, 없는 글자는 NotoSansKR로</summary>
        static void LinkFonts(TMP_FontAsset medium, TMP_FontAsset bold)
        {
            var noto = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(NotoPath);
            foreach (var f in new[] { medium, bold })
            {
                if (f == null) continue;
                if (noto != null)
                {
                    if (f.fallbackFontAssetTable == null) f.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!f.fallbackFontAssetTable.Contains(noto)) f.fallbackFontAssetTable.Add(noto);
                }
                EditorUtility.SetDirty(f);
            }
            if (medium != null && bold != null)
            {
                // fontWeightTable은 읽기 전용 속성이라 직렬화된 칸을 바로 고친다 (700 = Bold)
                var so = new SerializedObject(medium);
                var table = so.FindProperty("m_FontWeightTable");
                if (table != null && table.arraySize > 7)
                {
                    var regular = table.GetArrayElementAtIndex(7).FindPropertyRelative("regularTypeface");
                    if (regular != null) regular.objectReferenceValue = bold;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        /// <summary>TMP 기본 글꼴을 바꾼다: 글꼴을 따로 정하지 않은 모든 글자가 이 글꼴로 나온다</summary>
        static void SetTmpDefault(TMP_FontAsset font)
        {
            if (font == null) return;
            var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(TmpSettingsPath);
            if (settings == null) { Debug.LogWarning("[스크롤 UI] TMP Settings 없음: " + TmpSettingsPath); return; }
            var so = new SerializedObject(settings);
            var p = so.FindProperty("m_defaultFontAsset");
            if (p != null) p.objectReferenceValue = font;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
        }
    }
}
