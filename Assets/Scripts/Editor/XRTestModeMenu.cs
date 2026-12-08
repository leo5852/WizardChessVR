using UnityEditor;
using UnityEngine;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 메뉴 "WizardChess > 헤드셋(Quest Link)으로 테스트" (체크 메뉴, 내 컴퓨터에만 저장).
    /// </summary>
    /// <remarks>
    /// <para>팀 설정(XRI Settings의 XRDeviceSimulatorSettings)은 에디터에서 Play할 때마다 XR Interaction Simulator를 자동으로 만든다.
    /// 시뮬레이터는 실제 헤드셋 장치를 지우고 가짜 헤드셋으로 카메라를 움직이므로, Quest Link로 테스트하면
    /// 고개를 돌려도 화면이 따라오지 않는다.</para>
    /// <para>이 메뉴를 켜면 Play하는 동안만 그 설정을 메모리에서 끄고, Play가 끝나면 원래 값으로 되돌린다.
    /// 설정 파일은 바뀌지 않으므로 팀원에게 영향이 없다. 선택은 EditorPrefs(내 컴퓨터)에 저장된다.</para>
    /// </remarks>
    [InitializeOnLoad]
    public static class XRTestModeMenu
    {
        const string MenuPath = "WizardChess/헤드셋(Quest Link)으로 테스트";
        const string PrefKey = "WizardChess.XRTestMode.UseHeadset";
        const string SessionKey = "WizardChess.XRTestMode.OriginalAutoSimulator";   // 도메인 리로드를 건너 원래 값을 기억
        const string SettingsPath = "Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset";
        const string Field = "m_AutomaticallyInstantiateSimulatorPrefab";

        static XRTestModeMenu()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            // Play 도중 스크립트가 다시 로드됐거나 에디터가 비정상 종료됐다면, 편집 모드에서 원래 값으로 되돌린다
            if (!EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.delayCall += Restore;
        }

        public static bool UseHeadset => EditorPrefs.GetBool(PrefKey, false);

        [MenuItem(MenuPath, false, 100)]
        static void Toggle()
        {
            EditorPrefs.SetBool(PrefKey, !UseHeadset);
            Debug.Log("[WizardChess] " + (UseHeadset
                ? "헤드셋 테스트 모드 켬: Play할 때 XR Interaction Simulator를 만들지 않습니다 (Quest Link로 테스트)"
                : "헤드셋 테스트 모드 끔: Play할 때 XR Interaction Simulator를 씁니다 (키보드·마우스로 테스트)"));
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, UseHeadset);
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode && UseHeadset)
            {
                var prop = FindProperty(out var so);
                if (prop == null) return;
                if (!SessionState.GetBool(SessionKey + ".saved", false))
                {
                    SessionState.SetBool(SessionKey, prop.boolValue);
                    SessionState.SetBool(SessionKey + ".saved", true);
                }
                prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log("[WizardChess] 헤드셋 테스트 모드: 이번 Play에서는 XR Interaction Simulator를 만들지 않습니다");
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                Restore();
            }
        }

        static void Restore()
        {
            if (!SessionState.GetBool(SessionKey + ".saved", false)) return;
            var prop = FindProperty(out var so);
            if (prop != null)
            {
                prop.boolValue = SessionState.GetBool(SessionKey, true);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            SessionState.EraseBool(SessionKey);
            SessionState.EraseBool(SessionKey + ".saved");
        }

        static SerializedProperty FindProperty(out SerializedObject so)
        {
            so = null;
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SettingsPath);
            if (asset == null)
            {
                Debug.LogWarning("[WizardChess] XR Interaction Simulator 설정을 찾지 못했습니다: " + SettingsPath);
                return null;
            }
            so = new SerializedObject(asset);
            return so.FindProperty(Field);
        }
    }
}
