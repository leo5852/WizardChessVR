using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Audio
{
    /// <summary>
    /// 소리 재생 진입점. 어디서든 ID로 부른다.
    /// <code>
    /// Sound.Play(SoundIds.Click);                       // 2D (헤드 고정)
    /// Sound.PlayAt(SoundIds.Shatter, piece.position);   // 3D (월드 고정)
    /// Sound.PlayBgm(SoundIds.BgmGame);
    /// </code>
    /// </summary>
    public static class Sound
    {
        // 게임을 끄는 중이면 Instance가 null이다 (OnDisable·OnDestroy에서 불러도 새로 만들지 않게)
        public static void Play(string id) => SoundPlayer.Instance?.Play(id);
        /// <summary>월드 위치에서 3D로 재생한다. 재생한 소스를 돌려준다 (따라 움직이거나 중간에 끊을 때). 2D·없는 소리면 null</summary>
        public static AudioSource PlayAt(string id, Vector3 position) => SoundPlayer.Instance?.PlayAt(id, position);
        public static void PlayBgm(string id) => SoundPlayer.Instance?.PlayBgm(id);
        public static void StopBgm() => SoundPlayer.Instance?.PlayBgm(null);
        /// <summary>BGM을 작게 한다. 이유(reason)마다 따로 켜고 끈다 (예: 영창 듣는 중, 하늘 음성 말하는 중)</summary>
        public static void Duck(string reason, bool on)
        {
            // 끌 때는 이미 있는 것만. 없으면 줄일 BGM도 없다
            SoundPlayer player = on ? SoundPlayer.Instance : SoundPlayer.Existing;
            player?.Duck(reason, on);
        }
        /// <summary>버튼 클릭 소리. onClick.AddListener(Sound.Click)로 붙인다</summary>
        public static void Click() => Play(SoundIds.Click);
    }

    /// <summary>
    /// 소리를 실제로 내는 곳. 처음 쓸 때 스스로 만들어지고 씬이 바뀌어도 남는다.
    /// 볼륨은 BGM·효과음·음성 세 갈래로 나눈다 (하늘 음성은 VoiceVolume을 쓴다).
    /// </summary>
    public class SoundPlayer : MonoBehaviour
    {
        static SoundPlayer instance;
        static bool quitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // 에디터에서 도메인 리로드 없이 Play를 다시 켜도 처음 상태로
            instance = null;
            quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        static void OnQuitting() => quitting = true;

        /// <summary>이미 만들어진 것만 돌려준다. 없으면 null</summary>
        public static SoundPlayer Existing => instance;

        /// <summary>없으면 만든다. 게임을 끄는 중(에디터에서 Play 끄기 포함)이면 null</summary>
        public static SoundPlayer Instance
        {
            get
            {
                if (instance != null) return instance;
                if (quitting || !Application.isPlaying) return null;
                var go = new GameObject("SoundPlayer");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SoundPlayer>();
                return instance;
            }
        }

        [SerializeField, Range(0f, 1f)] float bgmVolume = 0.6f;
        [SerializeField, Range(0f, 1f)] float sfxVolume = 1f;
        [SerializeField, Range(0f, 1f)] float voiceVolume = 1f;
        [Tooltip("BGM을 작게 할 때 원래 크기에 곱하는 값")]
        [SerializeField, Range(0f, 1f)] float duckFactor = 0.25f;
        [SerializeField] float bgmFadeSeconds = 1.2f;
        [SerializeField] float duckFadeSeconds = 0.25f;

        const int SpatialPoolSize = 8;

        SoundLibrary library;
        AudioSource sfx2D;
        readonly AudioSource[] bgm = new AudioSource[2];
        int bgmCurrent;
        string bgmId;
        float bgmEntryVolume = 1f, previousEntryVolume = 1f;   // 시트 항목의 볼륨 (지금 곡, 앞 곡)
        float bgmFade = 1f;          // 0 → 1: 앞 곡에서 지금 곡으로 넘어가는 정도
        float duckLevel = 1f;        // 1이면 원래 크기, duckFactor면 작게
        readonly HashSet<string> duckReasons = new HashSet<string>();
        readonly List<AudioSource> spatialPool = new List<AudioSource>();
        int spatialNext;
        readonly HashSet<string> warnedMissing = new HashSet<string>();

        public float VoiceVolume => voiceVolume;

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcePath);
            if (library == null) Debug.LogWarning("[WizardChess] 소리 목록이 없습니다: Resources/" + SoundLibrary.ResourcePath);

            sfx2D = NewSource("SFX 2D", false);
            for (int i = 0; i < 2; i++)
            {
                bgm[i] = NewSource("BGM " + i, false);
                bgm[i].loop = true;
            }
            for (int i = 0; i < SpatialPoolSize; i++) spatialPool.Add(NewSource("SFX 3D " + i, true));
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        AudioSource NewSource(string name, bool spatial)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1f : 0f;
            if (spatial)
            {
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 1f;
                source.maxDistance = 30f;
            }
            return source;
        }

        SoundLibrary.Entry Get(string id)
        {
            SoundLibrary.Entry entry = library != null ? library.Find(id) : null;
            if (entry != null && entry.clip != null) return entry;
            // 아직 파일을 받지 않은 소리는 조용히 넘어간다. 한 번만 알린다
            if (warnedMissing.Add(id)) Debug.Log("[WizardChess] 소리 파일이 아직 없습니다: " + id);
            return null;
        }

        /// <summary>시트에 적힌 방식대로 재생한다. 3D 소리를 위치 없이 부르면 듣는 사람 자리에서 2D로 낸다</summary>
        public void Play(string id)
        {
            SoundLibrary.Entry e = Get(id);
            if (e == null) return;
            sfx2D.PlayOneShot(e.clip, e.volume * sfxVolume);
        }

        /// <summary>월드 위치에서 3D로 재생한다. 2D 소리면 위치를 무시한다. 3D로 재생했으면 그 소스를 돌려준다</summary>
        public AudioSource PlayAt(string id, Vector3 position)
        {
            SoundLibrary.Entry e = Get(id);
            if (e == null) return null;
            if (!e.spatial) { sfx2D.PlayOneShot(e.clip, e.volume * sfxVolume); return null; }
            AudioSource source = spatialPool[spatialNext];
            spatialNext = (spatialNext + 1) % spatialPool.Count;
            source.transform.position = position;
            source.clip = e.clip;
            source.volume = e.volume * sfxVolume;
            source.Play();
            return source;
        }

        /// <summary>BGM을 바꾼다. 같은 곡이면 그대로, null이면 멈춘다. 앞 곡과 겹쳐서 넘어간다</summary>
        public void PlayBgm(string id)
        {
            if (id == bgmId) return;
            bgmId = id;
            SoundLibrary.Entry e = id != null ? Get(id) : null;
            bgmCurrent = 1 - bgmCurrent;
            previousEntryVolume = bgmEntryVolume;
            bgmEntryVolume = e != null ? e.volume : 0f;
            AudioSource next = bgm[bgmCurrent];
            next.Stop();
            if (e != null)
            {
                next.clip = e.clip;
                next.Play();
            }
            bgmFade = 0f;
            ApplyBgmVolume();
        }

        public void Duck(string reason, bool on)
        {
            if (on) duckReasons.Add(reason);
            else duckReasons.Remove(reason);
        }

        void Update()
        {
            float target = duckReasons.Count > 0 ? duckFactor : 1f;
            duckLevel = Mathf.MoveTowards(duckLevel, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, duckFadeSeconds));
            if (bgmFade < 1f) bgmFade = Mathf.Min(1f, bgmFade + Time.unscaledDeltaTime / Mathf.Max(0.01f, bgmFadeSeconds));
            ApplyBgmVolume();
            AudioSource previous = bgm[1 - bgmCurrent];
            if (bgmFade >= 1f && previous.isPlaying) previous.Stop();
        }

        void ApplyBgmVolume()
        {
            float baseVolume = bgmVolume * duckLevel;
            bgm[bgmCurrent].volume = baseVolume * bgmFade * bgmEntryVolume;
            bgm[1 - bgmCurrent].volume = baseVolume * (1f - bgmFade) * previousEntryVolume;
        }
    }
}
