using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// ChessScene 조명: 달 뜬 밤하늘을 깔고, 환경광은 어두운 무채색으로, 반사는 하늘로 약하게 굽는다.
    /// 배경을 어둡게 해서 기물의 룬·장식 발광이 돋보이게 한다.
    /// </summary>
    /// <remarks>
    /// Quest 단독 실행이라 실시간 GI·라이트맵은 쓰지 않는다. 반사 큐브맵만 하늘로 구워 둔다.
    /// 하늘: Asset Store "Fantasy Skybox FREE"의 FS003_Night (달 뜬 푸른 밤하늘, 프라이빗 서브모듈 Assets/_Licensed/Skybox).
    /// </remarks>
    public static class SceneLightingSetup
    {
        const string ScenePath = "Assets/Scenes/ChessScene.unity";
        const string SkyboxPath = "Assets/_Licensed/Skybox/Panoramics/FS003/FS003_Night.mat";

        // 하늘(배경) 밝기. 낮을수록 어둡다
        const float SkyExposure = 0.3f;
        // 환경광: 하늘(파란 밤하늘)에서 받으면 홀 전체가 파래져서, 어두운 무채색 3색으로 따로 준다. 홀은 횃불이 밝힌다
        static readonly Color AmbientSky = new Color(0.20f, 0.20f, 0.23f);
        static readonly Color AmbientEquator = new Color(0.17f, 0.16f, 0.16f);
        static readonly Color AmbientGround = new Color(0.10f, 0.09f, 0.08f);
        // 하늘 반사 세기. 높으면 돌·판·기물이 하늘색으로 물든다
        const float ReflectionIntensity = 0.3f;

        [MenuItem("WizardChess/아트/대국 조명 맞추기")]
        public static void Run()
        {
            // 열린 씬에 저장 안 한 수정이 있으면 먼저 물어본다. 취소하면 아무것도 바꾸지 않는다
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxPath);
            if (sky == null) { Debug.LogError("[조명 설정] 하늘 머티리얼이 없습니다 (서브모듈 Assets/_Licensed 확인): " + SkyboxPath); return; }
            sky.SetFloat("_Exposure", SkyExposure);
            EditorUtility.SetDirty(sky);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = ReflectionIntensity;

            // 해: 거의 흰 빛을 약하게. 홀은 횃불이 밝힌다. 그림자는 부드럽고 옅게
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional) continue;
                light.color = new Color(1f, 0.96f, 0.92f);
                light.intensity = 0.5f;
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.5f;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                EditorUtility.SetDirty(light);
                EditorUtility.SetDirty(light.transform);
            }

            // 라이트맵 없이 환경(앰비언트 프로브·반사 큐브맵)만 굽기
            Lightmapping.bakedGI = false;
            Lightmapping.realtimeGI = false;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            bool ok = Lightmapping.Bake();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[조명 설정] " + (ok ? "끝" : "굽기 실패"));
        }
    }
}
