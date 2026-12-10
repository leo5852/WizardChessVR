using System.IO;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WizardChess.Player;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 메뉴 "WizardChess > 개발1: 탑승 테스트 씬 만들기" / "개발1: 통합 테스트 씬 만들기 (지휘 패널 포함)".
    /// ChessScene을 복사해 개인 테스트 씬을 만들고, 플레이어 체험 컴포넌트를 붙이고 연결까지 한다.
    /// </summary>
    /// <remarks>
    /// 테스트 씬 메뉴는 ChessScene 원본을 건드리지 않는다. 빌드 씬에 합치는 것은 따로 "빌드 씬(ChessScene)에 플레이어 기능 붙이기" 메뉴로 한다(12-11 사용자 결정).
    /// 탑승 테스트 씬: 이미 있으면 복사는 건너뛰고, 빠진 컴포넌트와 연결만 채운다(여러 번 눌러도 안전).
    /// 통합 테스트 씬: 개발 2의 지휘 패널 등 ChessScene 최신 내용을 그대로 쓰도록 누를 때마다 ChessScene에서 새로 복사한다.
    /// </remarks>
    public static class PlayerTestSceneSetup
    {
        const string SourceScene = "Assets/Scenes/ChessScene.unity";
        const string TestFolder = "Assets/Scenes/Test";
        const string TestScene = TestFolder + "/Test_Boarding.unity";
        const string IntegrationScene = TestFolder + "/Test_Integration.unity";
        const string CaptureScene = TestFolder + "/Test_Capture.unity";
        const string ResourceFolder = "Assets/Resources/WizardChess";
        const string FadeMaterialPath = ResourceFolder + "/PlayerFade.mat";

        [MenuItem("WizardChess/개발1: 탑승 테스트 씬 만들기")]
        public static void CreateOrUpdate() => Build(TestScene, false);

        [MenuItem("WizardChess/개발1: 통합 테스트 씬 만들기 (지휘 패널 포함)")]
        public static void CreateIntegration() => Build(IntegrationScene, true);

        /// <summary>기물별 잡기 연출만 골라 재생하는 씬. 통합 테스트 씬과 같이 만들고 CaptureTestBench를 붙인다.</summary>
        [MenuItem("WizardChess/개발1: 잡기 연출 테스트 씬 만들기 (기물별)")]
        public static void CreateCaptureTest()
        {
            var go = Build(CaptureScene, true);
            if (go == null) return;
            var bench = Ensure<WizardChess.DevTools.CaptureTestBench>(go);
            Set(bench, "dev", go.GetComponent<WizardChess.DevTools.DevBoardTools>());
            Set(bench, "boarding", go.GetComponent<PlayerBoarding>());
            var scene = go.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[WizardChess] 잡기 연출 테스트 씬 준비 완료: " + CaptureScene
                      + "\n조작: Play 후 왼쪽 위 버튼 또는 1~6 = 킹·퀸·룩·비숍·나이트·폰, 7 = 방식(상대가 잡기/탑승 기물 잃기/지휘로 잡기/탄 기물로 잡기), 8 = 다시, P = 여섯 기물 연속");
        }

        static GameObject Build(string testScene, bool recopy)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;

            EnsureFadeMaterial();

            bool exists = AssetDatabase.LoadAssetAtPath<SceneAsset>(testScene) != null;
            if (exists && recopy)
            {
                // 열려 있는 씬을 덮어쓰지 않게 먼저 원본으로 옮겨 둔다.
                // 지우고 새로 만들면 .meta의 GUID가 매번 바뀌므로 내용만 덮어쓴다.
                if (EditorSceneManager.GetActiveScene().path == testScene)
                    EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Single);
                File.Copy(SourceScene, testScene, true);
                AssetDatabase.ImportAsset(testScene, ImportAssetOptions.ForceUpdate);
            }
            if (!exists)
            {
                if (!AssetDatabase.IsValidFolder(TestFolder)) AssetDatabase.CreateFolder("Assets/Scenes", "Test");
                if (!AssetDatabase.CopyAsset(SourceScene, testScene))
                {
                    Debug.LogError("[WizardChess] " + SourceScene + "을 복사하지 못했습니다.");
                    return null;
                }
            }

            var scene = EditorSceneManager.OpenScene(testScene, OpenSceneMode.Single);

            var go = SetupPlayer(true);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = go;

            Debug.Log("[WizardChess] 테스트 씬 준비 완료: " + testScene
                      + "\n조작: 대국 시작 후 레이저로 탈 기물(폰 제외) 클릭 → 걸어서 칸에 서서 A(F5)로 확인 · 교체는 개발자 도구 창"
                      + (Object.FindAnyObjectByType<WizardChess.Command.CommandPanel>() != null ? " · 지휘 패널 왼손 X(F7)" : ""));
            return go;
        }

        /// <summary>
        /// 열려 있는 씬에 플레이어 체험 오브젝트(PlayerExperience)와 컴포넌트를 붙이고 연결한다. 이미 있으면 빠진 것만 채운다.
        /// 일시정지·저장·튜토리얼(LobbyMenu가 붙임)과 상대 턴 연출(PlayerBoarding이 붙임)은 실행 중에 코드로 붙는다.
        /// </summary>
        /// <param name="devTools">개발자 도구(DevBoardTools)도 붙일지. 빌드 씬에는 넣지 않는다</param>
        static GameObject SetupPlayer(bool devTools)
        {
            var go = GameObject.Find("PlayerExperience");
            if (go == null) go = new GameObject("PlayerExperience");

            var boarding = Ensure<PlayerBoarding>(go);
            var hint = Ensure<PlayerHint>(go);
            var walk = Ensure<WalkMoveInput>(go);
            var input = Ensure<BoardingInput>(go);
            var gesture = Ensure<SwingGestureDetector>(go);
            var capture = Ensure<CaptureCinematic>(go);
            var dev = devTools ? Ensure<WizardChess.DevTools.DevBoardTools>(go) : null;
            var placer = Ensure<RoomBoardPlacer>(go);
            var markers = Ensure<FloorMarkers>(go);
            var fader = Ensure<NearPieceFader>(go);
            var steps = Ensure<PlayerFootsteps>(go);

            var flow = Object.FindAnyObjectByType<GameFlow>();
            var view = Object.FindAnyObjectByType<BoardView>();
            var adapter = Object.FindAnyObjectByType<BoardInputAdapter>();
            var origin = Object.FindAnyObjectByType<XROrigin>();

            Set(boarding, "gameFlow", flow);
            Set(boarding, "boardView", view);
            Set(boarding, "inputAdapter", adapter);
            Set(boarding, "xrOrigin", origin);
            Set(boarding, "hint", hint);
            if (origin != null) Set(boarding, "weaponHand", FindDeep(origin.transform, "Right Controller"));
            Set(hint, "font", FindKoreanFont());
            Set(boarding, "placer", placer);
            Set(boarding, "markers", markers);
            Set(placer, "boardView", view);
            Set(placer, "xrOrigin", origin);
            Set(markers, "boardView", view);
            Set(markers, "labelFont", FindKoreanFont());
            Set(fader, "boarding", boarding);
            Set(steps, "boarding", boarding);
            Set(walk, "boarding", boarding);
            Set(input, "boarding", boarding);
            Set(gesture, "boarding", boarding);
            Set(capture, "boarding", boarding);
            Set(capture, "gesture", gesture);
            if (dev != null)
            {
                Set(dev, "gameFlow", flow);
                Set(dev, "boarding", boarding);
            }

            string missing = (flow == null ? " GameFlow" : "") + (view == null ? " BoardView" : "")
                             + (adapter == null ? " BoardInputAdapter" : "") + (origin == null ? " XROrigin" : "");
            if (missing.Length > 0) Debug.LogWarning("[WizardChess] 씬에서 찾지 못한 것:" + missing);
            return go;
        }

        /// <summary>
        /// 빌드 씬(ChessScene)에 플레이어 체험을 붙인다 (12-11, 사용자 결정: 개발 1이 ChessScene에 직접 합침).
        /// 통합 테스트 씬과 같은 구성에서 개발자 도구만 뺀다. 여러 번 눌러도 안전하다.
        /// </summary>
        [MenuItem("WizardChess/개발1: 빌드 씬(ChessScene)에 플레이어 기능 붙이기")]
        public static void ApplyToBuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureFadeMaterial();
            var scene = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Single);
            var go = SetupPlayer(false);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = go;
            Debug.Log("[WizardChess] 빌드 씬에 플레이어 기능을 붙였습니다: " + SourceScene);
        }

        /// <summary>첫 칸에 머티리얼을 넣고 나머지(선택 인자)는 null로 둔 인자 배열</summary>
        static object[] Fill(this object[] args, Material m)
        {
            if (args.Length > 0) args[0] = m;
            return args;
        }

        static T Ensure<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        /// <summary>인스펙터 칸이 비어 있을 때만 채운다 (팀원이 직접 넣은 값은 그대로 둔다).</summary>
        static void Set(Object target, string field, Object value)
        {
            if (target == null || value == null) return;
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null || p.objectReferenceValue != null) return;
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        static TMP_FontAsset FindKoreanFont()
        {
            foreach (var guid in AssetDatabase.FindAssets("NotoSansKR t:TMP_FontAsset"))
            {
                var f = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>블링크용 반투명 검정 머티리얼 (URP Unlit, Transparent). Resources에 있어야 빌드에도 들어간다.</summary>
        static void EnsureFadeMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(FadeMaterialPath) != null) return;

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogWarning("[WizardChess] URP Unlit 셰이더를 찾지 못해 블링크 머티리얼을 만들지 못했습니다. 블링크는 순간 전환으로 동작합니다.");
                return;
            }
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(ResourceFolder)) AssetDatabase.CreateFolder("Assets/Resources", "WizardChess");

            var m = new Material(shader) { name = "PlayerFade" };
            m.SetFloat("_Surface", 1f);                    // Transparent
            m.SetFloat("_Blend", 0f);                      // Alpha
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0f));
            // Transparent 설정 (URP 인스펙터에서 Surface Type을 Transparent로 바꿀 때와 같은 값)
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            // URP 버전에 따라 필요한 나머지 키워드는 URP의 정리 함수에 맡긴다 (없거나 실패해도 위 설정으로 동작)
            try
            {
                var fn = typeof(BaseShaderGUI).GetMethod("SetMaterialKeywords",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (fn != null) fn.Invoke(null, new object[fn.GetParameters().Length].Fill(m));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[WizardChess] URP 키워드 정리를 건너뜁니다: " + e.Message);
            }
            m.renderQueue = (int)RenderQueue.Overlay;      // 다른 반투명 물체보다 나중에 그려 화면을 덮는다

            AssetDatabase.CreateAsset(m, FadeMaterialPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[WizardChess] 블링크 머티리얼 생성: " + FadeMaterialPath);
        }
    }
}
