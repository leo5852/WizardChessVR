using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WizardChess.Lobby;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 메뉴 "WizardChess/타이틀: 대기 공간 연결 (ChessScene)": ChessScene에 대기 공간(타이틀·대국 설정·떠다니는 기물)을 붙인다.
    /// </summary>
    /// <remarks>
    /// <para>GameFlow의 Start Game On Play를 꺼서 Play하면 바로 대국이 아니라 타이틀부터 시작하게 한다.
    /// 여러 번 눌러도 안전하다(이미 있으면 연결만 다시 한다).</para>
    /// <para>통합 테스트 씬(Test_Integration)은 ChessScene을 복사해 만드므로, 이 메뉴 뒤에 "개발1: 통합 테스트 씬 만들기"를 다시 누르면 따라 들어간다.</para>
    /// </remarks>
    public static class LobbySetup
    {
        const string ScenePath = "Assets/Scenes/ChessScene.unity";

        [MenuItem("WizardChess/타이틀: 대기 공간 연결 (ChessScene)")]
        public static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var flow = Object.FindAnyObjectByType<GameFlow>();
            var board = Object.FindAnyObjectByType<BoardView>();
            if (flow == null || board == null)
            {
                Debug.LogError("[대기 공간 설정] ChessScene에 GameFlow·BoardView가 없습니다");
                return;
            }

            // 타이틀이 StartNewGame을 부를 때까지 대국을 시작하지 않는다
            var f = new SerializedObject(flow);
            f.FindProperty("startGameOnPlay").boolValue = false;
            f.ApplyModifiedPropertiesWithoutUndo();

            var lobby = GameObject.Find("Lobby");
            if (lobby == null) lobby = new GameObject("Lobby");
            // GetComponent는 에디터에서 가짜 null을 줄 수 있어 ?? 대신 == null로 본다
            var pieces = lobby.GetComponent<LobbyPieces>();
            if (pieces == null) pieces = lobby.AddComponent<LobbyPieces>();
            var env = lobby.GetComponent<LobbyEnvironment>();
            if (env == null) env = lobby.AddComponent<LobbyEnvironment>();
            var menu = lobby.GetComponent<LobbyMenu>();
            if (menu == null) menu = lobby.AddComponent<LobbyMenu>();

            var p = new SerializedObject(pieces);
            p.FindProperty("gameFlow").objectReferenceValue = flow;
            p.FindProperty("boardView").objectReferenceValue = board;
            p.ApplyModifiedPropertiesWithoutUndo();

            var e = new SerializedObject(env);
            e.FindProperty("boardView").objectReferenceValue = board;
            e.FindProperty("hall").objectReferenceValue = Object.FindAnyObjectByType<WizardChess.Environment.DungeonHall>();
            e.ApplyModifiedPropertiesWithoutUndo();

            // 대기 공간의 검은 안개(Linear)가 빌드에서 셰이더 변형째 빠지지 않게 남긴다.
            // Exp·Exp2는 쓰지 않으니 뺀다 (셋 다 남기면 안개 쓰는 셰이더 변형이 4배, Linear만이면 2배)
            var gfx = new SerializedObject(UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings());
            var strip = gfx.FindProperty("m_FogStripping");
            var keepLinear = gfx.FindProperty("m_FogKeepLinear");
            if (strip != null && keepLinear != null)
            {
                strip.intValue = 1;   // Custom
                keepLinear.boolValue = true;
                var keepExp = gfx.FindProperty("m_FogKeepExp");
                var keepExp2 = gfx.FindProperty("m_FogKeepExp2");
                if (keepExp != null) keepExp.boolValue = false;
                if (keepExp2 != null) keepExp2.boolValue = false;
                gfx.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }

            var m = new SerializedObject(menu);
            m.FindProperty("gameFlow").objectReferenceValue = flow;
            m.FindProperty("boardView").objectReferenceValue = board;
            m.FindProperty("pieces").objectReferenceValue = pieces;
            m.FindProperty("environment").objectReferenceValue = env;
            m.FindProperty("logoSprite").objectReferenceValue = ImportLogo();
            m.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[대기 공간 설정] 끝: ChessScene에 Lobby(LobbyMenu·LobbyPieces·LobbyEnvironment)를 붙이고 Start Game On Play를 껐습니다."
                      + " 탑승까지 보려면 \"개발1: 통합 테스트 씬 만들기\"를 다시 누르세요.");
        }

        const string LogoPath = "Assets/Art/UI/WizardChessLogo.png";

        /// <summary>타이틀 로고 그림을 UI 스프라이트로 들여온다 (투명 배경, 멀리서 봐도 덜 반짝이게 밉맵)</summary>
        static Sprite ImportLogo()
        {
            var importer = AssetImporter.GetAtPath(LogoPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[대기 공간 설정] 로고 그림이 없습니다: " + LogoPath + " (글자 로고를 씁니다)");
                return null;
            }
            if (importer.textureType != TextureImporterType.Sprite || !importer.mipmapEnabled || !importer.alphaIsTransparency)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
        }

        // Play 중 시뮬레이터 없이 메뉴 흐름을 보는 용도
        [MenuItem("WizardChess/타이틀: (Play 중) 새 게임 누르기")]
        static void PressNewGame() => Object.FindAnyObjectByType<LobbyMenu>()?.DebugPressNewGame();

        [MenuItem("WizardChess/타이틀: (Play 중) 초심자·백으로 시작")]
        static void StartEasyWhite() => Object.FindAnyObjectByType<LobbyMenu>()?.DebugStart(Difficulty.Easy, Core.PieceColor.White);

        [MenuItem("WizardChess/타이틀: (Play 중) 타이틀로 누르기")]
        static void PressReturnToTitle() => Object.FindAnyObjectByType<LobbyMenu>()?.ReturnToTitle();

        [MenuItem("WizardChess/타이틀: (Play 중) 새 게임 누르기", true)]
        [MenuItem("WizardChess/타이틀: (Play 중) 초심자·백으로 시작", true)]
        [MenuItem("WizardChess/타이틀: (Play 중) 타이틀로 누르기", true)]
        static bool IsPlaying() => Application.isPlaying;

        [MenuItem("WizardChess/타이틀: 진행 기록 지우기 (초심자만 열림)")]
        static void ResetProgress()
        {
            GameProgress.ResetAll();
            Debug.Log("[대기 공간 설정] 진행 기록을 지웠습니다");
        }
    }
}
