using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Audio
{
    /// <summary>
    /// 소리를 내는 곳 하나 (기획 #9). 다른 스크립트는 <see cref="GameSound"/>의 정적 함수만 부르면 된다.
    /// </summary>
    /// <remarks>
    /// <para><b>3D/2D</b>: 소리마다 정해져 있다(<see cref="SoundSpec"/>). 3D 소리는 준 위치(기물·발밑)에서 나고,
    /// 2D 소리는 위치를 줘도 무시하고 머리에 붙어서 들린다.</para>
    /// <para><b>겹칠 때</b>: 1순위(체크·결과·불가)가 나는 동안 나머지를, 2순위(잡기·깨짐·영창 성공)가 나는 동안
    /// 3순위 이하와 BGM을 작게 줄인다. 영창을 듣는 동안(<see cref="GameSound.SetListening"/>)은 모두 줄인다.</para>
    /// <para><b>BGM</b>: 장소가 바뀔 때만 바꾸고, 끊지 않고 짧게 겹쳐 넘긴다. 일시정지 중에는 대국 BGM을 줄인다.</para>
    /// <para>씬에 없어도 된다. 처음 소리를 낼 때 스스로 만들어진다(<see cref="SoundDirector"/>가 씬 시작 때 만든다).</para>
    /// </remarks>
    [DefaultExecutionOrder(-100)]
    public class SoundSystem : MonoBehaviour
    {
        public static SoundSystem Instance { get; private set; }

        [Tooltip("비우면 Resources/WizardChess/SoundLibrary를 읽는다. 그것도 없으면 전부 임시 소리")]
        [SerializeField] SoundLibrary library;
        [Range(0f, 1f)] [SerializeField] float masterVolume = 1f;

        [Header("겹칠 때")]
        [Tooltip("앞 순위 소리가 나는 동안 뒤 순위 소리의 크기 (배율)")]
        [Range(0f, 1f)] [SerializeField] float duckVolume = 0.45f;
        [Tooltip("영창을 듣는 동안 모든 소리의 크기 (마이크가 게임 소리를 같이 받지 않게)")]
        [Range(0f, 1f)] [SerializeField] float listeningVolume = 0.2f;
        [Tooltip("일시정지 중 대국 BGM 크기")]
        [Range(0f, 1f)] [SerializeField] float pausedMusicVolume = 0.35f;
        [Tooltip("크기를 바꿀 때 걸리는 시간 (초). 0이면 딸깍거린다")]
        [SerializeField] float volumeSmoothing = 0.08f;

        [Header("3D 소리")]
        [Tooltip("이 거리까지는 크기가 그대로 (m). 칸 크기 정도")]
        [SerializeField] float minDistance = 0.6f;
        [SerializeField] float maxDistance = 12f;

        [Header("BGM")]
        [SerializeField] float crossfadeTime = 1.5f;
        [SerializeField] int voiceCount = 16;

        class Voice
        {
            public AudioSource Source;
            public int Tier;
            public float BaseVolume;
            public float EndTime;     // 반복이면 float.MaxValue
            public int LoopHandle;    // 반복 소리 번호 (0이면 한 번)
            public float FadeOutUntil; // 반복을 끄는 중이면 그 시각
            public float Started;
        }

        readonly List<Voice> voices = new List<Voice>();

        /// <summary>최근에 낸 소리 (시각, 이름). 테스트·개발자 도구용, 최대 32개</summary>
        public static readonly Queue<string> Recent = new Queue<string>();

        static void Remember(string text)
        {
            if (Recent.Count >= 32) Recent.Dequeue();
            Recent.Enqueue(Time.unscaledTime.ToString("0.00") + " " + text);
        }
        AudioSource musicA, musicB;
        AudioSource musicCurrent;
        BgmId currentBgm = BgmId.None;
        float musicTarget, musicFadeStart, musicFromVolume;
        int nextLoopHandle = 1;
        bool listening, paused;

        // ───────────────────────── 만들기 ─────────────────────────

        public static SoundSystem Ensure()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<SoundSystem>();
            if (existing != null) { existing.Init(); return existing; }
            var go = new GameObject("WizardChessSound");
            return go.AddComponent<SoundSystem>();
        }

        void Awake() => Init();

        void Init()
        {
            if (Instance == this) return;
            if (Instance != null) { Destroy(gameObject); return; }
            Instance = this;
            if (library == null) library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcePath);
            ProceduralSounds.Prewarm();

            for (int i = 0; i < voiceCount; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.dopplerLevel = 0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = minDistance;
                src.maxDistance = maxDistance;
                voices.Add(new Voice { Source = src });
            }
            musicA = MakeMusicSource("MusicA");
            musicB = MakeMusicSource("MusicB");
        }

        AudioSource MakeMusicSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.priority = 0;   // Unity가 소리 수를 줄일 때 BGM은 끊지 않게
            src.volume = 0f;
            return src;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ───────────────────────── 효과음 ─────────────────────────

        /// <summary>소리를 한 번 낸다. 3D 소리는 position에서, 2D 소리는 position을 무시한다.</summary>
        public void Play(SoundId id, Vector3? position, float volumeScale = 1f)
        {
            var spec = SoundSpec.Of(id);
            AudioClip clip = PickClip(id, out float entryVolume);
            if (clip == null) return;

            Voice v = TakeVoice(spec.Tier);
            Setup(v, spec, position);
            v.Source.clip = clip;
            v.Source.loop = false;
            v.Source.pitch = 1f + (spec.PitchJitter > 0f ? Random.Range(-spec.PitchJitter, spec.PitchJitter) : 0f);
            v.BaseVolume = spec.Volume * entryVolume * volumeScale;
            v.EndTime = Time.unscaledTime + clip.length / Mathf.Max(0.01f, v.Source.pitch);
            v.LoopHandle = 0;
            v.FadeOutUntil = 0f;
            v.Started = Time.unscaledTime;
            v.Source.volume = TargetVolume(v);
            v.Source.Play();
            Remember(spec.Code + " " + spec.Name + (spec.Spatial && position.HasValue ? " @" + position.Value.ToString("F1") : ""));
        }

        /// <summary>반복 소리를 시작하고 번호를 돌려준다. 끝낼 때 <see cref="StopLoop"/>에 그 번호를 준다.</summary>
        public int StartLoop(SoundId id, Vector3? position, float volumeScale = 1f)
        {
            var spec = SoundSpec.Of(id);
            AudioClip clip = PickClip(id, out float entryVolume);
            if (clip == null) return 0;

            Voice v = TakeVoice(spec.Tier);
            Setup(v, spec, position);
            v.Source.clip = clip;
            v.Source.loop = true;
            v.Source.pitch = 1f;
            v.BaseVolume = spec.Volume * entryVolume * volumeScale;
            v.EndTime = float.MaxValue;
            v.LoopHandle = nextLoopHandle++;
            v.FadeOutUntil = 0f;
            v.Started = Time.unscaledTime;
            v.Source.volume = 0f;   // 부드럽게 커진다 (Update)
            v.Source.Play();
            Remember(spec.Code + " " + spec.Name + " (반복 시작)");
            return v.LoopHandle;
        }

        public void StopLoop(int handle, float fadeTime = 0.25f)
        {
            if (handle == 0) return;
            foreach (var v in voices)
                if (v.LoopHandle == handle && v.FadeOutUntil == 0f)
                    v.FadeOutUntil = Time.unscaledTime + Mathf.Max(0.01f, fadeTime);
        }

        public void MoveLoop(int handle, Vector3 position)
        {
            foreach (var v in voices)
                if (v.LoopHandle == handle) v.Source.transform.position = position;
        }

        void Setup(Voice v, SoundSpec spec, Vector3? position)
        {
            v.Tier = spec.Tier;
            v.Source.priority = 32 * spec.Tier;   // 순위가 높을수록 Unity가 덜 끊는다
            if (spec.Spatial && position.HasValue)
            {
                v.Source.spatialBlend = 1f;
                v.Source.transform.position = position.Value;
            }
            else
            {
                v.Source.spatialBlend = 0f;
                v.Source.transform.localPosition = Vector3.zero;
            }
        }

        /// <summary>쉬는 소리 칸을 찾고, 없으면 가장 덜 중요하고 오래된 한 번짜리 소리를 끊는다.</summary>
        Voice TakeVoice(int tier)
        {
            Voice best = null;
            foreach (var v in voices)
                if (!v.Source.isPlaying) { v.LoopHandle = 0; return v; }
            foreach (var v in voices)
            {
                if (v.LoopHandle != 0) continue;
                if (best == null || v.Tier > best.Tier || (v.Tier == best.Tier && v.Started < best.Started)) best = v;
            }
            best ??= voices[0];
            best.Source.Stop();
            best.LoopHandle = 0;
            return best;
        }

        AudioClip PickClip(SoundId id, out float volume)
        {
            volume = 1f;
            var e = library != null ? library.Find(id) : null;
            if (e != null)
            {
                volume = e.volume;
                if (e.clips != null && e.clips.Length > 0)
                {
                    var c = e.clips[Random.Range(0, e.clips.Length)];
                    if (c != null) return c;
                }
            }
            return ProceduralSounds.Get(id);
        }

        // ───────────────────────── BGM ─────────────────────────

        public BgmId CurrentBgm => currentBgm;

        /// <summary>곡을 바꾼다. 같은 곡이면 아무 일도 없다. None이면 서서히 멈춘다.</summary>
        public void PlayBgm(BgmId id, float fadeTime = -1f)
        {
            if (id == currentBgm) return;
            if (fadeTime < 0f) fadeTime = crossfadeTime;
            currentBgm = id;
            Remember("BGM " + id);

            // 지금 곡은 다른 쪽으로 넘겨 서서히 줄이고, 새 곡을 빈 쪽에서 시작한다
            AudioSource from = musicCurrent;
            AudioSource to = from == musicA ? musicB : musicA;
            // 바로 전에 넘기던 곡이 아직 남아 있으면 끊는다 (빨리 두 번 바꾼 경우)
            if (fadingOut != null && fadingOut != from) { fadingOut.Stop(); fadingOut.volume = 0f; }
            musicFromVolume = from != null ? from.volume : 0f;
            musicFadeStart = Time.unscaledTime;
            musicFadeTime = Mathf.Max(0.01f, fadeTime);
            fadingOut = from;

            if (id == BgmId.None)
            {
                musicCurrent = null;
                return;
            }

            var e = library != null ? library.Find(id) : null;
            AudioClip clip = e != null && e.clip != null ? e.clip : ProceduralSounds.Get(id);
            musicTarget = e != null ? e.volume : (id == BgmId.Game ? 0.22f : 0.3f);
            to.clip = clip;
            to.volume = 0f;
            to.Play();
            musicCurrent = to;
        }

        float musicFadeTime = 1f;
        AudioSource fadingOut;

        public bool Listening { get => listening; set => listening = value; }
        public bool Paused { get => paused; set => paused = value; }

        // ───────────────────────── 크기 ─────────────────────────

        /// <summary>지금 나고 있는 한 번짜리 소리 중 가장 높은 순위 (1이 가장 높음). 없으면 99</summary>
        int TopTier()
        {
            int top = 99;
            float now = Time.unscaledTime;
            foreach (var v in voices)
                if (v.LoopHandle == 0 && v.Source.isPlaying && v.EndTime > now && v.Tier < top) top = v.Tier;
            return top;
        }

        float duckFor(int tier, int top) => top <= 2 && tier > top ? duckVolume : 1f;

        float TargetVolume(Voice v)
        {
            float vol = v.BaseVolume * masterVolume * duckFor(v.Tier, TopTier());
            if (listening) vol *= listeningVolume;
            if (v.FadeOutUntil > 0f) vol = 0f;
            return vol;
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float k = volumeSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime / volumeSmoothing);
            int top = TopTier();

            foreach (var v in voices)
            {
                if (!v.Source.isPlaying) continue;
                if (v.FadeOutUntil > 0f && now >= v.FadeOutUntil)
                {
                    v.Source.Stop();
                    v.LoopHandle = 0;
                    v.FadeOutUntil = 0f;
                    continue;
                }
                float target = v.BaseVolume * masterVolume * duckFor(v.Tier, top);
                if (listening) target *= listeningVolume;
                if (v.FadeOutUntil > 0f) target = 0f;
                // 한 번짜리 소리는 시작을 깎지 않게 바로, 반복·줄이기만 부드럽게
                if (v.LoopHandle == 0 && now - v.Started < 0.02f) v.Source.volume = target;
                else v.Source.volume = Mathf.Lerp(v.Source.volume, target, k);
            }

            // BGM: 겹쳐 넘기기 + 줄이기
            float fade = Mathf.Clamp01((now - musicFadeStart) / musicFadeTime);
            if (fadingOut != null)
            {
                fadingOut.volume = musicFromVolume * (1f - fade);
                if (fade >= 1f) { fadingOut.Stop(); fadingOut = null; }
            }
            if (musicCurrent != null)
            {
                float target = musicTarget * masterVolume;
                if (top <= 2) target *= duckVolume;
                if (listening) target *= listeningVolume;
                if (paused) target *= pausedMusicVolume;
                float ramped = target * fade;   // 새 곡은 겹쳐 넘기는 동안 커진다
                musicCurrent.volume = fade < 1f ? ramped : Mathf.Lerp(musicCurrent.volume, target, k);
            }
        }
    }

    /// <summary>
    /// 소리를 내는 정적 함수 모음. 어느 스크립트에서나 <c>GameSound.PlayAt(SoundId.Move, 위치)</c>처럼 부른다.
    /// </summary>
    public static class GameSound
    {
        /// <summary>캡처 연출(개발 1)이 잡기·깨짐 소리를 직접 낼 때 true. 그러면 SoundDirector는 잡기 소리를 내지 않는다.</summary>
        public static bool CaptureHandledByCinematic { get; set; }

        /// <summary>2D 소리, 또는 3D 소리를 머리 위치에서</summary>
        public static void Play(SoundId id, float volumeScale = 1f) => SoundSystem.Ensure().Play(id, null, volumeScale);

        /// <summary>3D 소리는 position에서, 2D 소리는 위치 무시</summary>
        public static void PlayAt(SoundId id, Vector3 position, float volumeScale = 1f) => SoundSystem.Ensure().Play(id, position, volumeScale);

        public static int StartLoop(SoundId id, Vector3? position = null, float volumeScale = 1f) => SoundSystem.Ensure().StartLoop(id, position, volumeScale);

        public static void StopLoop(int handle, float fadeTime = 0.25f)
        {
            if (SoundSystem.Instance != null) SoundSystem.Instance.StopLoop(handle, fadeTime);
        }

        public static void PlayBgm(BgmId id) => SoundSystem.Ensure().PlayBgm(id);

        /// <summary>영창을 듣는 동안 true (기획 #9: BGM과 효과음을 작게 줄인다)</summary>
        public static void SetListening(bool on) => SoundSystem.Ensure().Listening = on;

        /// <summary>일시정지 메뉴가 열린 동안 true (대국 BGM을 작게)</summary>
        public static void SetPaused(bool on) => SoundSystem.Ensure().Paused = on;
    }
}
