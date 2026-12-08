using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using WizardChess.Audio;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 메뉴 "WizardChess > 사운드: 소리 목록·미리 듣기".
    /// 기획 #9의 효과음 20개와 BGM 2곡을 한눈에 보고, 눌러서 들어 보고, 소리 파일을 끼워 넣는다.
    /// </summary>
    /// <remarks>
    /// 소리 목록 파일은 <c>Assets/Resources/WizardChess/SoundLibrary.asset</c>. 파일 칸이 비어 있으면 코드로 만든 임시 소리가 난다.
    /// Play 중에는 실제 게임과 같은 경로(GameSound)로 낸다 → 겹침 줄이기·3D까지 같이 들을 수 있다.
    /// </remarks>
    public class SoundLibraryWindow : EditorWindow
    {
        const string AssetPath = "Assets/Resources/" + SoundLibrary.ResourcePath + ".asset";

        SoundLibrary library;
        SerializedObject so;
        Vector2 scroll;
        AudioSource previewSource;

        [MenuItem("WizardChess/사운드: 소리 목록·미리 듣기")]
        static void Open() => GetWindow<SoundLibraryWindow>("사운드");

        void OnEnable()
        {
            library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(AssetPath);
        }

        void OnDisable()
        {
            StopPreview();
            if (previewSource != null) DestroyImmediate(previewSource.gameObject);
        }

        public static SoundLibrary CreateOrFill()
        {
            var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(AssetPath);
            if (lib == null)
            {
                string dir = System.IO.Path.GetDirectoryName(AssetPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
                if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Resources", "WizardChess");
                lib = CreateInstance<SoundLibrary>();
                lib.FillMissingEntries();
                AssetDatabase.CreateAsset(lib, AssetPath);
            }
            else if (lib.FillMissingEntries()) EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            return lib;
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("기획 #9 사운드. 파일 칸이 비어 있으면 코드로 만든 임시 소리가 납니다.\n"
                + "▶로 들어 보고, 소리 파일을 칸에 끌어다 놓으면 바로 바뀝니다. Chess.com 소리는 넣지 마세요(라이선스).", MessageType.None);

            if (library == null)
            {
                if (GUILayout.Button("소리 목록 만들기 (Resources/WizardChess/SoundLibrary)", GUILayout.Height(28)))
                    library = CreateOrFill();
                EditorGUILayout.Space();
                DrawPreviewOnly();
                return;
            }

            if (so == null || so.targetObject != library) so = new SerializedObject(library);
            so.Update();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("빠진 칸 채우기")) { library.FillMissingEntries(); EditorUtility.SetDirty(library); so = new SerializedObject(library); }
                if (GUILayout.Button("■ 모두 멈춤")) StopPreview();
                if (GUILayout.Button("목록 파일 선택")) Selection.activeObject = library;
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("BGM", EditorStyles.boldLabel);
            var music = so.FindProperty("music");
            for (int i = 0; i < music.arraySize; i++)
            {
                var e = music.GetArrayElementAtIndex(i);
                var id = (BgmId)e.FindPropertyRelative("id").enumValueIndex;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("▶", GUILayout.Width(26))) PreviewBgm(id);
                    EditorGUILayout.LabelField(id == BgmId.Lobby ? "LB 대기 공간" : "GM 대국", GUILayout.Width(110));
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("clip"), GUIContent.none);
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("volume"), GUIContent.none, GUILayout.Width(120));
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("효과음  (순위 1이 가장 잘 들림 · 3D = 기물 위치에서)", EditorStyles.boldLabel);
            var sounds = so.FindProperty("sounds");
            for (int i = 0; i < sounds.arraySize; i++)
            {
                var e = sounds.GetArrayElementAtIndex(i);
                var id = (SoundId)e.FindPropertyRelative("id").enumValueIndex;
                var spec = SoundSpec.Of(id);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("▶", GUILayout.Width(26))) PreviewSound(id);
                    EditorGUILayout.LabelField(spec.Code + " " + spec.Name, GUILayout.Width(130));
                    EditorGUILayout.LabelField(spec.Tier + "순위 " + (spec.Spatial ? "3D" : "2D"), GUILayout.Width(60));
                    var clipsProp = e.FindPropertyRelative("clips");
                    if (clipsProp.arraySize == 0) clipsProp.arraySize = 1;
                    EditorGUILayout.PropertyField(clipsProp.GetArrayElementAtIndex(0), GUIContent.none);
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("volume"), GUIContent.none, GUILayout.Width(120));
                }
            }
            EditorGUILayout.EndScrollView();
            so.ApplyModifiedProperties();
        }

        void DrawPreviewOnly()
        {
            EditorGUILayout.LabelField("임시 소리 미리 듣기", EditorStyles.boldLabel);
            foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
            {
                var spec = SoundSpec.Of(id);
                if (GUILayout.Button("▶ " + spec.Code + " " + spec.Name, EditorStyles.miniButton)) PreviewSound(id);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("▶ BGM 대기")) PreviewBgm(BgmId.Lobby);
                if (GUILayout.Button("▶ BGM 대국")) PreviewBgm(BgmId.Game);
                if (GUILayout.Button("■ 멈춤")) StopPreview();
            }
        }

        // ───────────────────────── 미리 듣기 ─────────────────────────

        void PreviewSound(SoundId id)
        {
            if (Application.isPlaying) { GameSound.Play(id); return; }
            AudioClip clip = null;
            var e = library != null ? library.Find(id) : null;
            if (e != null && e.clips != null && e.clips.Length > 0) clip = e.clips[0];
            if (clip == null) clip = ProceduralSounds.Get(id);
            PlayClip(clip, ProceduralSounds.IsLoop(id), SoundSpec.Of(id).Volume * (e != null ? e.volume : 1f));
        }

        void PreviewBgm(BgmId id)
        {
            if (Application.isPlaying) { GameSound.PlayBgm(id); return; }
            var e = library != null ? library.Find(id) : null;
            AudioClip clip = e != null && e.clip != null ? e.clip : ProceduralSounds.Get(id);
            PlayClip(clip, true, 1f);
        }

        void PlayClip(AudioClip clip, bool loop, float volume)
        {
            StopPreview();
            if (clip == null) return;
            if (previewSource == null)
            {
                var go = EditorUtility.CreateGameObjectWithHideFlags("SoundPreview", HideFlags.HideAndDontSave, typeof(AudioSource));
                previewSource = go.GetComponent<AudioSource>();
                previewSource.playOnAwake = false;
                previewSource.spatialBlend = 0f;
            }
            previewSource.clip = clip;
            previewSource.loop = loop;
            previewSource.volume = Mathf.Clamp01(volume);
            previewSource.Play();
            // 에디터에서 AudioSource가 소리를 내지 않는 버전이면 내부 미리 듣기 함수로
            if (!previewSource.isPlaying) PlayInternal(clip, loop);
        }

        void StopPreview()
        {
            if (previewSource != null) previewSource.Stop();
            var stop = AudioUtil?.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public);
            stop?.Invoke(null, null);
        }

        static Type AudioUtil => typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");

        static void PlayInternal(AudioClip clip, bool loop)
        {
            var t = AudioUtil;
            if (t == null) return;
            foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public))
            {
                if (m.Name != "PlayPreviewClip") continue;
                var ps = m.GetParameters();
                if (ps.Length == 3) { m.Invoke(null, new object[] { clip, 0, loop }); return; }
                if (ps.Length == 1) { m.Invoke(null, new object[] { clip }); return; }
            }
        }
    }
}
