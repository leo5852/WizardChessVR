using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WizardChess.Environment;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 던전 배경(DungeonHall)을 ChessScene에 연결하고, Quest용으로 던전 텍스처 크기와 횃불 빛 설정을 맞춘다.
    /// </summary>
    public static class DungeonSetup
    {
        const string ScenePath = "Assets/Scenes/ChessScene.unity";
        const string PackRoot = "Assets/_Licensed/Dungeon/";

        [MenuItem("WizardChess/아트/던전 배경 연결")]
        public static void Run()
        {
            // 열린 씬에 저장 안 한 수정이 있으면 먼저 물어본다. 취소하면 아무것도 바꾸지 않는다
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // 4K 텍스처 → Quest용 1024
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PackRoot + "Textures" }))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (ti.maxTextureSize == 1024) continue;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }

            // 횃불 점광원이 보이도록 URP 추가 광원을 픽셀 단위로, 물체당 4개까지
            var urp = GraphicsSettings.defaultRenderPipeline;
            if (urp != null)
            {
                var so = new SerializedObject(urp);
                so.FindProperty("m_AdditionalLightsRenderingMode").intValue = 1;   // Per Pixel
                so.FindProperty("m_AdditionalLightsPerObjectLimit").intValue = 4;
                so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urp);
            }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var hall = Object.FindAnyObjectByType<DungeonHall>();
            if (hall == null) hall = new GameObject("DungeonHall").AddComponent<DungeonHall>();

            var s = new SerializedObject(hall);
            s.FindProperty("boardView").objectReferenceValue = Object.FindAnyObjectByType<BoardView>();
            var hide = s.FindProperty("hideWhenBuilt");
            var plane = GameObject.Find("Plane");
            hide.arraySize = plane != null ? 1 : 0;
            if (plane != null) hide.GetArrayElementAtIndex(0).objectReferenceValue = plane;
            Set(s, "floorTile", "Tile_A");
            Set(s, "wall", "Wall_A");
            Set(s, "pillar", "Pillar_A");
            Set(s, "wallHalf", "Wall_C");
            Set(s, "archWall", "Wall_B");
            Set(s, "pillarTop", "Pillar_B");
            Set(s, "handrail", "Handrail_A");
            Set(s, "handrailPost", "Handrail_B");
            Set(s, "stairs", "Step_A");
            Set(s, "wallTorch", "Torch_A");
            s.FindProperty("skyViewYaw").floatValue = 0f;   // 문 너머로 달 쪽 하늘
            s.FindProperty("maxTorchLights").intValue = 8;   // 뒷벽 2 + 계단 기둥 2 + 옆벽 하나 걸러 4
            s.FindProperty("torchColor").colorValue = new Color(1f, 0.84f, 0.66f);   // 주황기를 뺀 따뜻한 흰빛
            s.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[던전 설정] 끝");
        }

        /// <summary>
        /// 체스판 정중앙 위 조명(BoardTopLight)을 ChessBoard에 붙인다. 지금 열린 씬에 적용하고 저장한다.
        /// 시험용으로 씬에 직접 넣은 "Point Light"는 이 조명과 겹치므로 지운다.
        /// </summary>
        [MenuItem("WizardChess/아트/보드 위 조명 연결")]
        static void SetupBoardTopLight()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.Log("[보드 조명] 플레이 중에는 하지 않는다"); return; }
            var view = Object.FindAnyObjectByType<WizardChess.BoardView>();
            if (view == null) { Debug.Log("[보드 조명] BoardView 없음"); return; }
            if (view.GetComponent<BoardTopLight>() == null) view.gameObject.AddComponent<BoardTopLight>();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.gameObject.name == "Point Light" && l.transform.parent == null && l.GetComponents<Component>().Length <= 3)
                {
                    Debug.Log("[보드 조명] 시험용 조명 지움: " + l.gameObject.name);
                    Object.DestroyImmediate(l.gameObject);
                }
            var scene = view.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[보드 조명] 끝");
        }

        [MenuItem("WizardChess/디버그/모든 횃불 켜기 (플레이 중)")]
        static void LightAllTorches()
        {
            var hall = Object.FindAnyObjectByType<DungeonHall>();
            if (hall == null || !hall.IsBuilt) { Debug.Log("[던전 설정] 홀 없음"); return; }
            Debug.Log("[던전 설정] 꺼져 있던 횃불 " + hall.LightAllTorches() + "개를 켰다 (시안 확인용, 다시 재생하면 원래대로)");
        }

        [MenuItem("WizardChess/디버그/던전 사진 찍기 (플레이 중)")]
        static void Snapshot()
        {
            var hall = Object.FindAnyObjectByType<DungeonHall>();
            if (hall == null || !hall.IsBuilt) { Debug.Log("[던전 설정] 홀 없음"); return; }
            var camGo = new GameObject("snap");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            var rt = new RenderTexture(1280, 800, 24);
            cam.targetTexture = rt;
            Transform t = hall.transform;
            var shots = new (string n, Vector3 pos, Vector3 look)[]
            {
                ("top", t.TransformPoint(new Vector3(0f, 22f, -2f)), t.TransformPoint(new Vector3(0f, 0f, 1f))),
                ("eye", t.TransformPoint(new Vector3(0f, 1.6f, -3f)), t.TransformPoint(new Vector3(0f, 1.6f, 10f))),
                ("back", t.TransformPoint(new Vector3(0f, 1.6f, 3f)), t.TransformPoint(new Vector3(0f, 1.6f, -10f))),
                ("side", t.TransformPoint(new Vector3(-2f, 1.6f, 0f)), t.TransformPoint(new Vector3(10f, 1.4f, 0f))),
                ("door", t.TransformPoint(new Vector3(0f, 3.6f, 13f)), t.TransformPoint(new Vector3(0f, 4.2f, 30f))),
                ("stairside", t.TransformPoint(new Vector3(-6f, 1.6f, 6f)), t.TransformPoint(new Vector3(-6f, 0.6f, 20f))),   // 계단 옆 바닥 (하늘 틈 확인용)
            };
            foreach (var s in shots)
            {
                cam.transform.position = s.pos;
                cam.transform.LookAt(s.look);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes("Temp/dungeon_" + s.n + ".png", tex.EncodeToPNG());
            }
            RenderTexture.active = null;
            Object.DestroyImmediate(camGo); rt.Release();
            Debug.Log("[던전 설정] 사진 저장");
        }

        static void Set(SerializedObject s, string field, string prefabName)
        {
            s.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PackRoot + "Prefabs/" + prefabName + ".prefab");
        }
    }
}
