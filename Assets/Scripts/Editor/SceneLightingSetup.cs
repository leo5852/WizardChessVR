using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// ChessScene 조명: 그림자가 새까맣지 않게 환경광을 밝히고, 광택이 비치도록 환경 반사를 굽는다.
    /// </summary>
    /// <remarks>
    /// Quest 단독 실행이라 실시간 GI·라이트맵은 쓰지 않는다. 환경광(3색 그라데이션)과 하늘 반사 큐브맵만 구워 둔다.
    /// </remarks>
    public static class SceneLightingSetup
    {
        const string ScenePath = "Assets/Scenes/ChessScene.unity";

        [MenuItem("WizardChess/아트/대국 조명 맞추기")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);

            // 환경광: 그림자 쪽도 밝게 보이도록 3색 그라데이션
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.70f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.55f, 0.57f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.34f, 0.31f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;

            // 해: 조금 따뜻하고 밝게, 그림자는 부드럽고 옅게
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional) continue;
                light.color = new Color(1f, 0.96f, 0.90f);
                light.intensity = 1.25f;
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
            Debug.Log("[조명 설정] " + (ok ? "끝" : "굽기 실패"));
        }
    }
}
