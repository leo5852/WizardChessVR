using System;
using UnityEngine;

namespace WizardChess.Audio
{
    /// <summary>
    /// 실제 소리 파일 목록. <c>Resources/WizardChess/SoundLibrary.asset</c>에 두면 SoundSystem이 읽는다.
    /// </summary>
    /// <remarks>
    /// 파일을 넣지 않은 소리는 코드로 만든 임시 소리(<see cref="ProceduralSounds"/>)가 대신 난다.
    /// 그래서 소리 파일을 찾는 대로 하나씩 끼워 넣으면 되고, 씬은 건드릴 필요가 없다.
    /// 메뉴 "WizardChess > 사운드: 소리 목록·미리 듣기"에서 만들고 들어 볼 수 있다.
    /// Chess.com 소리는 라이선스 때문에 넣지 않는다(기획 #9).
    /// </remarks>
    [CreateAssetMenu(menuName = "WizardChess/Sound Library", fileName = "SoundLibrary")]
    public class SoundLibrary : ScriptableObject
    {
        public const string ResourcePath = "WizardChess/SoundLibrary";

        [Serializable]
        public class SoundEntry
        {
            public SoundId id;
            [Tooltip("여러 개면 무작위로 하나. 비우면 임시 소리")]
            public AudioClip[] clips = new AudioClip[0];
            [Tooltip("기본 크기(SoundSpec)에 곱하는 값")]
            [Range(0f, 2f)] public float volume = 1f;
        }

        [Serializable]
        public class MusicEntry
        {
            public BgmId id;
            [Tooltip("비우면 임시 곡")]
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.3f;
        }

        public SoundEntry[] sounds = new SoundEntry[0];
        public MusicEntry[] music = new MusicEntry[0];

        public SoundEntry Find(SoundId id)
        {
            if (sounds == null) return null;
            foreach (var e in sounds) if (e != null && e.id == id) return e;
            return null;
        }

        public MusicEntry Find(BgmId id)
        {
            if (music == null) return null;
            foreach (var e in music) if (e != null && e.id == id) return e;
            return null;
        }

        /// <summary>빠진 소리·곡 칸을 채운다 (에디터 메뉴에서 씀). 바뀌었으면 true.</summary>
        public bool FillMissingEntries()
        {
            bool changed = false;
            var list = new System.Collections.Generic.List<SoundEntry>(sounds ?? new SoundEntry[0]);
            foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
                if (Find(id) == null) { list.Add(new SoundEntry { id = id }); changed = true; }
            list.Sort((a, b) => a.id.CompareTo(b.id));
            sounds = list.ToArray();

            var mlist = new System.Collections.Generic.List<MusicEntry>(music ?? new MusicEntry[0]);
            foreach (BgmId id in Enum.GetValues(typeof(BgmId)))
                if (id != BgmId.None && Find(id) == null)
                {
                    mlist.Add(new MusicEntry { id = id, volume = id == BgmId.Game ? 0.22f : 0.3f });
                    changed = true;
                }
            music = mlist.ToArray();
            return changed;
        }
    }
}
