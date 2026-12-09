using System;
using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Audio
{
    /// <summary>
    /// 소리 ID → 소리 파일과 재생 설정. Resources/WizardChess/SoundLibrary 에셋 하나를 쓴다.
    /// 소리 파일을 받으면 인스펙터에서 해당 ID의 Clip 칸에 넣기만 하면 된다. 비어 있으면 그 소리는 나지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "WizardChess/Sound Library", fileName = "SoundLibrary")]
    public class SoundLibrary : ScriptableObject
    {
        public const string ResourcePath = "WizardChess/SoundLibrary";

        [Serializable]
        public class Entry
        {
            [Tooltip("구글 시트의 ID (SoundIds)")]
            public string id;
            [Tooltip("어디에 쓰는지 (시트의 사용처)")]
            public string note;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("켜면 3D 공간 음향 (월드 고정), 끄면 2D (헤드 고정)")]
            public bool spatial;
        }

        [SerializeField] List<Entry> entries = new List<Entry>();

        Dictionary<string, Entry> byId;

        public Entry Find(string id)
        {
            if (byId == null)
            {
                byId = new Dictionary<string, Entry>();
                foreach (Entry e in entries)
                    if (e != null && !string.IsNullOrEmpty(e.id)) byId[e.id] = e;
            }
            return id != null && byId.TryGetValue(id, out Entry found) ? found : null;
        }

        void OnValidate() => byId = null;
    }
}
