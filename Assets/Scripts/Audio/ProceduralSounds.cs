using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using UnityEngine;

namespace WizardChess.Audio
{
    /// <summary>
    /// 소리 파일이 없을 때 쓰는 임시 소리. 전부 코드로 합성한다(외부 소리를 쓰지 않으므로 라이선스 걱정 없음).
    /// </summary>
    /// <remarks>
    /// <para>기획 #9의 느낌을 따랐다: 체스 소리는 나무 기물이 판에 닿는 "톡", 체크·결과는 종소리,
    /// 마법 소리(블링크·휘두르기·활)는 바람·빛 소리, 깨짐은 돌 부서지는 소리.</para>
    /// <para>합성은 시간이 걸리므로 시작할 때 백그라운드 스레드에서 미리 만든다(<see cref="Prewarm"/>).
    /// AudioClip은 메인 스레드에서만 만들 수 있어서, 숫자 배열만 미리 만들고 처음 쓸 때 클립으로 바꾼다.</para>
    /// <para>BGM 두 곡은 16초짜리 이음매 없는 반복 곡이다. 음이 끝에서 넘치면 앞으로 감아 넣어서 이어 붙여도 끊기지 않는다.</para>
    /// </remarks>
    public static class ProceduralSounds
    {
        public const int Rate = 22050;

        static readonly ConcurrentDictionary<int, float[]> rendered = new ConcurrentDictionary<int, float[]>();
        static readonly ConcurrentDictionary<int, AudioClip> clips = new ConcurrentDictionary<int, AudioClip>();
        static Task prewarm;

        static int Key(SoundId id) => (int)id;
        static int Key(BgmId id) => 1000 + (int)id;

        public static bool IsLoop(SoundId id) => id == SoundId.AiThink;

        /// <summary>모든 임시 소리를 백그라운드에서 미리 합성한다. 여러 번 불러도 한 번만 한다.</summary>
        public static void Prewarm()
        {
            if (prewarm != null) return;
            prewarm = Task.Run(() =>
            {
                // 대국 BGM을 먼저: 대국이 바로 시작되는 씬이 많다
                Cache(Key(BgmId.Game), () => Render(BgmId.Game));
                foreach (SoundId id in Enum.GetValues(typeof(SoundId))) Cache(Key(id), () => Render(id));
                Cache(Key(BgmId.Lobby), () => Render(BgmId.Lobby));
            });
        }

        static float[] Cache(int key, Func<float[]> make) => rendered.GetOrAdd(key, _ => make());

        public static AudioClip Get(SoundId id) =>
            clips.GetOrAdd(Key(id), k => MakeClip("Proc_" + SoundSpec.Of(id).Code, Cache(k, () => Render(id))));

        public static AudioClip Get(BgmId id) =>
            id == BgmId.None ? null : clips.GetOrAdd(Key(id), k => MakeClip("Proc_BGM_" + id, Cache(k, () => Render(id))));

        /// <summary>BGM이 아직 합성 중이면 false (그 사이 Get을 부르면 메인 스레드에서 직접 만들어 잠깐 멈춘다)</summary>
        public static bool IsReady(BgmId id) => id == BgmId.None || rendered.ContainsKey(Key(id));

        static AudioClip MakeClip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ───────────────────────── 효과음 ─────────────────────────

        public static float[] Render(SoundId id)
        {
            Synth s;
            switch (id)
            {
                case SoundId.Move:
                    s = new Synth(0.18f, seed: 1);
                    Knock(s, 0f, 1f, 1f);
                    break;

                case SoundId.Capture:
                    s = new Synth(0.25f, seed: 2);
                    Knock(s, 0f, 1.35f, 1f);
                    Knock(s, 0.028f, 0.95f, 0.75f);
                    break;

                case SoundId.Check:
                    s = new Synth(0.7f, seed: 3);
                    Knock(s, 0f, 1f, 0.6f);
                    Bell(s, 0.012f, 1046.5f, 0.35f, 0.22f);
                    Bell(s, 0.012f, 1568f, 0.2f, 0.18f);
                    break;

                case SoundId.Castle:
                    s = new Synth(0.32f, seed: 4);
                    Knock(s, 0f, 1f, 0.9f);
                    Knock(s, 0.11f, 0.85f, 1f);
                    break;

                case SoundId.Promote:
                    s = new Synth(0.65f, seed: 5);
                    Knock(s, 0f, 1f, 0.7f);
                    float[] up = { 523.3f, 659.3f, 784f, 1046.5f };
                    for (int i = 0; i < up.Length; i++) s.Tone(0.04f + i * 0.07f, 0.3f, up[i], up[i], 0.3f, 0.003f, 0.12f, Wave.Triangle);
                    break;

                case SoundId.GameStart:
                    s = new Synth(1.1f, seed: 6);
                    Bell(s, 0f, 523.3f, 0.3f, 0.45f);
                    Bell(s, 0.06f, 659.3f, 0.28f, 0.45f);
                    Bell(s, 0.12f, 784f, 0.28f, 0.5f);
                    break;

                case SoundId.Checkmate:
                    s = new Synth(1.8f, seed: 7);
                    Bell(s, 0f, 784f, 0.3f, 0.5f);
                    Bell(s, 0.18f, 659.3f, 0.3f, 0.55f);
                    Bell(s, 0.36f, 523.3f, 0.32f, 0.7f);
                    s.Tone(0.36f, 1.4f, 261.6f, 261.6f, 0.22f, 0.02f, 0.6f, Wave.Triangle);
                    break;

                case SoundId.Resign:
                    s = new Synth(1.4f, seed: 8);
                    Bell(s, 0f, 659.3f, 0.28f, 0.5f);
                    Bell(s, 0.25f, 440f, 0.3f, 0.6f);
                    break;

                case SoundId.Draw:
                    s = new Synth(1.3f, seed: 9);
                    for (int i = 0; i < 2; i++)
                    {
                        Bell(s, i * 0.22f, 587.3f, 0.28f, 0.5f);
                        Bell(s, i * 0.22f, 880f, 0.12f, 0.4f);
                    }
                    break;

                case SoundId.Illegal:
                    // 진동처럼 짧게 두 번 (기획 #6 Error)
                    s = new Synth(0.26f, seed: 10);
                    s.Tone(0f, 0.09f, 155f, 145f, 0.35f, 0.003f, 0.2f, Wave.SoftSquare);
                    s.Tone(0.13f, 0.09f, 155f, 145f, 0.35f, 0.003f, 0.2f, Wave.SoftSquare);
                    break;

                case SoundId.Blink:
                    s = new Synth(0.45f, seed: 11);
                    s.Noise(0f, 0.45f, 1f, 0.15f, 0.12f, 400f, 2600f, 0.35f);
                    s.Tone(0f, 0.45f, 220f, 660f, 0.08f, 0.15f, 0.15f);
                    break;

                case SoundId.Swing:
                    s = new Synth(0.32f, seed: 12);
                    s.Noise(0f, 0.32f, 1f, 0.07f, 0.09f, 2600f, 450f, 0.3f);
                    break;

                case SoundId.Shatter:
                    s = new Synth(0.85f, seed: 13);
                    s.Noise(0f, 0.35f, 1f, 0.001f, 0.08f, 2600f, 1000f, 1.2f);
                    s.Noise(0.015f, 0.3f, 0.6f, 0.001f, 0.06f, 1500f, 700f, 1.0f);
                    s.Tone(0f, 0.25f, 140f, 60f, 0.6f, 0.001f, 0.07f);
                    for (int i = 0; i < 28; i++)
                    {
                        float r = (float)s.Rng.NextDouble();
                        float st = 0.02f + 0.68f * r * r;   // 처음에 많이, 갈수록 드물게
                        float a = 0.55f * (1f - st);
                        s.Noise(st, 0.02f, a, 0.0005f, 0.004f, 1800f + 1600f * (float)s.Rng.NextDouble(), 2000f, 0.4f);
                        float f = 1100f + 1500f * (float)s.Rng.NextDouble();
                        s.Tone(st, 0.03f, f, f * 0.95f, a * 0.3f, 0.0005f, 0.008f);
                    }
                    break;

                case SoundId.PawnAttack:
                    s = new Synth(0.36f, seed: 14);
                    s.Tone(0f, 0.32f, 115f, 45f, 0.9f, 0.002f, 0.08f);
                    s.Noise(0f, 0.09f, 0.6f, 0.001f, 0.02f, 900f, 300f, 0.8f);
                    break;

                case SoundId.BowShot:
                    s = new Synth(0.48f, seed: 15);
                    s.Tone(0f, 0.3f, 330f, 320f, 0.3f, 0.001f, 0.08f, Wave.Triangle);   // 시위 튕김
                    s.Tone(0.01f, 0.42f, 2000f, 300f, 0.45f, 0.002f, 0.12f, Wave.Triangle);   // 빛줄기
                    s.Tone(0.01f, 0.42f, 2600f, 420f, 0.18f, 0.002f, 0.1f);
                    s.Noise(0f, 0.15f, 0.3f, 0.001f, 0.04f, 3000f, 1500f, 0.5f);
                    break;

                case SoundId.Footstep:
                    s = new Synth(0.13f, seed: 16);
                    s.Noise(0f, 0.11f, 0.8f, 0.002f, 0.02f, 700f, 300f, 0.9f);
                    s.Tone(0f, 0.1f, 95f, 70f, 0.5f, 0.002f, 0.03f);
                    break;

                case SoundId.ListenStart:
                    s = new Synth(0.22f, seed: 17);
                    s.Tone(0f, 0.09f, 660f, 880f, 0.4f, 0.004f, 0.05f);
                    s.Tone(0.08f, 0.12f, 880f, 1320f, 0.35f, 0.004f, 0.05f);
                    break;

                case SoundId.ChantSuccess:
                    s = new Synth(1f, seed: 18);
                    float[] sparkle = { 784f, 988f, 1174.7f, 1568f };
                    for (int i = 0; i < sparkle.Length; i++) Bell(s, i * 0.05f, sparkle[i], 0.22f, 0.35f);
                    s.Noise(0f, 0.8f, 0.12f, 0.05f, 0.25f, 3200f, 3200f, 0.5f, highpass: true);
                    break;

                case SoundId.AiThink:
                    return RenderThinkLoop();

                case SoundId.ButtonClick:
                    s = new Synth(0.05f, seed: 20);
                    s.Tone(0f, 0.04f, 2200f, 1800f, 0.5f, 0.0005f, 0.008f);
                    s.Noise(0f, 0.02f, 0.3f, 0.0003f, 0.004f, 3200f, 3000f, 0.5f);
                    break;

                default:
                    s = new Synth(0.1f);
                    break;
            }
            s.Normalize(0.9f);
            return s.Data;
        }

        /// <summary>나무 기물이 판에 닿는 "톡". pitch로 높낮이, amp로 세기</summary>
        static void Knock(Synth s, float start, float pitch, float amp)
        {
            s.Noise(start, 0.05f, 0.9f * amp, 0.001f, 0.012f, 1800f * pitch, 900f * pitch, 0.6f);
            s.Tone(start, 0.14f, 300f * pitch, 220f * pitch, 0.6f * amp, 0.001f, 0.03f);
            s.Tone(start, 0.1f, 750f * pitch, 700f * pitch, 0.2f * amp, 0.001f, 0.015f);
        }

        /// <summary>종소리: 기음 + 배음 두 개(빨리 사라짐)</summary>
        static void Bell(Synth s, float start, float f, float amp, float decay)
        {
            float dur = decay * 5f;
            s.Tone(start, dur, f, f, amp, 0.002f, decay);
            s.Tone(start, dur, f * 2.01f, f * 2.01f, amp * 0.3f, 0.002f, decay * 0.55f);
            s.Tone(start, dur, f * 3.02f, f * 3.02f, amp * 0.12f, 0.002f, decay * 0.35f);
        }

        /// <summary>AI 생각: 낮게 웅웅거리는 2초 반복. 모든 주파수가 2초에 정수 번 돌아서 이음매가 없다.</summary>
        static float[] RenderThinkLoop()
        {
            int n = Rate * 2;
            var d = new float[n];
            const double TwoPi = Math.PI * 2;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate;
                double hum = (0.6 + 0.4 * Math.Sin(TwoPi * 1.0 * t)) * (0.5 * Math.Sin(TwoPi * 110 * t) + 0.15 * Math.Sin(TwoPi * 220 * t));
                double shimmer = (0.5 + 0.5 * Math.Sin(TwoPi * 0.5 * t)) * 0.08 * (Math.Sin(TwoPi * 880 * t) + 0.6 * Math.Sin(TwoPi * 1320 * t));
                d[i] = (float)(hum + shimmer);
            }
            Synth.Normalize(d, 0.8f);
            return d;
        }

        // ───────────────────────── BGM ─────────────────────────

        public static float[] Render(BgmId id)
        {
            switch (id)
            {
                case BgmId.Lobby: return RenderLobby();
                case BgmId.Game: return RenderGame();
                default: return new float[1];
            }
        }

        /// <summary>대기 공간: 가볍고 밝게. 120bpm 펑크 느낌 8마디 (16초 반복)</summary>
        static float[] RenderLobby()
        {
            var s = new Synth(16f, wrap: true, seed: 100);
            const float beat = 0.5f, bar = 2f;
            // 2마디씩: Cmaj7 · Am7 · Dm7 · G7
            float[] roots = { 130.8f, 110f, 146.8f, 98f };
            float[][] chords =
            {
                new[] { 329.6f, 392f, 493.9f },
                new[] { 261.6f, 329.6f, 392f },
                new[] { 349.2f, 440f, 523.3f },
                new[] { 349.2f, 493.9f, 587.3f },
            };
            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                int c = b / 2;
                float root = roots[c];

                // 킥·스네어
                s.Tone(t0, 0.2f, 120f, 50f, 0.5f, 0.002f, 0.06f);
                s.Tone(t0 + 2 * beat, 0.2f, 120f, 50f, 0.5f, 0.002f, 0.06f);
                for (int k = 1; k <= 3; k += 2)
                {
                    s.Noise(t0 + k * beat, 0.12f, 0.22f, 0.001f, 0.04f, 1800f, 1200f, 1f);
                    s.Tone(t0 + k * beat, 0.08f, 200f, 180f, 0.1f, 0.001f, 0.03f);
                }
                // 하이햇 8분음표, 엇박을 세게
                for (int h = 0; h < 8; h++)
                    s.Noise(t0 + h * beat * 0.5f, 0.04f, h % 2 == 1 ? 0.12f : 0.06f, 0.0005f, 0.012f, 3400f, 3400f, 0.5f, highpass: true);

                // 베이스: 당김음
                float[] bt = { 0f, 0.75f, 1.5f, 2.5f, 3f };
                float[] bf = { 1f, 1f, 2f, 1.5f, 1f };
                float[] bd = { 0.35f, 0.2f, 0.3f, 0.25f, 0.3f };
                for (int k = 0; k < bt.Length; k++)
                    s.Tone(t0 + bt[k] * beat, bd[k], root * bf[k], root * bf[k], 0.35f, 0.004f, 0.15f, Wave.Triangle);

                // 코드 찍기 (엇박)
                float[] st = { 0.5f, 1.75f, 2.5f };
                float[] sa = { 0.12f, 0.07f, 0.12f };
                for (int k = 0; k < st.Length; k++)
                    foreach (float f in chords[c])
                        s.Tone(t0 + st[k] * beat, 0.18f, f, f, sa[k], 0.003f, 0.07f, Wave.Triangle);

                // 두 마디마다 반짝이는 종
                if (b % 2 == 0)
                {
                    float top = chords[c][chords[c].Length - 1] * 2f;
                    Bell(s, t0 + 0.02f, top, 0.07f, 0.4f);
                }
            }
            s.Normalize(0.8f);
            return s.Data;
        }

        /// <summary>대국: 차분하고 낮게, 영창과 효과음을 가리지 않게. 느린 화음 패드 (16초 반복)</summary>
        static float[] RenderGame()
        {
            var s = new Synth(16f, wrap: true, seed: 200);
            // 4초씩: Am · F · C · G
            float[][] chords =
            {
                new[] { 110f, 164.8f, 220f, 261.6f },
                new[] { 87.3f, 130.8f, 174.6f, 220f },
                new[] { 130.8f, 196f, 261.6f, 329.6f },
                new[] { 98f, 146.8f, 196f, 246.9f },
            };
            for (int c = 0; c < 4; c++)
            {
                float t0 = c * 4f;
                foreach (float f in chords[c])
                {
                    s.Pad(t0, 1.5f, 2.8f, 1.6f, f, 0.5f, Wave.Sine);
                    s.Pad(t0, 1.5f, 2.8f, 1.6f, f * 1.004f, 0.18f, Wave.Triangle);
                }
                // 2초마다 낮은 종 한 번
                Bell(s, t0 + 0.3f, chords[c][3] * 2f, 0.07f, 1.1f);
                Bell(s, t0 + 2.3f, chords[c][2] * 2f, 0.05f, 1.1f);
            }
            s.Normalize(0.75f);
            return s.Data;
        }

        // ───────────────────────── 합성 도구 ─────────────────────────

        public enum Wave { Sine, Triangle, SoftSquare }

        sealed class Synth
        {
            public readonly float[] Data;
            public readonly System.Random Rng;
            readonly bool wrap;
            readonly int n;

            public Synth(float seconds, bool wrap = false, int seed = 0)
            {
                n = Mathf.Max(1, (int)(seconds * Rate));
                Data = new float[n];
                this.wrap = wrap;
                Rng = new System.Random(seed);
            }

            void Add(int i, float v)
            {
                if (wrap) Data[((i % n) + n) % n] += v;
                else if (i >= 0 && i < n) Data[i] += v;
            }

            static double Osc(Wave w, double phase)
            {
                double p = phase - Math.Floor(phase);
                switch (w)
                {
                    case Wave.Triangle: return 1.0 - 4.0 * Math.Abs(p - 0.5);
                    case Wave.SoftSquare: return Math.Tanh(3.0 * Math.Sin(2 * Math.PI * p));
                    default: return Math.Sin(2 * Math.PI * p);
                }
            }

            /// <summary>
            /// 음 하나. 주파수는 f0 → f1로 지수로 미끄러지고, 소리 크기는 attack(초) 동안 커진 뒤 decay(시정수, 초)로 줄어든다.
            /// 끝 5ms는 딸깍 소리가 나지 않게 줄인다.
            /// </summary>
            public void Tone(float start, float dur, float f0, float f1, float amp, float attack, float decay, Wave w = Wave.Sine)
            {
                int s0 = (int)(start * Rate), len = (int)(dur * Rate);
                double phase = 0, ratio = Math.Log(f1 / f0);
                for (int k = 0; k < len; k++)
                {
                    double t = (double)k / Rate;
                    double f = f0 == f1 ? f0 : f0 * Math.Exp(ratio * t / dur);
                    phase += f / Rate;
                    double env = t < attack ? t / attack : Math.Exp(-(t - attack) / decay);
                    double tail = Math.Min(1.0, (dur - t) / 0.005);
                    Add(s0 + k, (float)(amp * env * tail * Osc(w, phase)));
                }
            }

            /// <summary>패드: attack 동안 커지고 hold 동안 유지한 뒤 release 동안 사라진다.</summary>
            public void Pad(float start, float attack, float hold, float release, float f, float amp, Wave w)
            {
                float dur = attack + hold + release;
                int s0 = (int)(start * Rate), len = (int)(dur * Rate);
                double phase = 0;
                for (int k = 0; k < len; k++)
                {
                    double t = (double)k / Rate;
                    phase += f / Rate;
                    double env;
                    if (t < attack) { double a = t / attack; env = a * a * (3 - 2 * a); }   // 부드럽게
                    else if (t < attack + hold) env = 1;
                    else { double r = (t - attack - hold) / release; env = 1 - r * r * (3 - 2 * r); }
                    Add(s0 + k, (float)(amp * env * Osc(w, phase)));
                }
            }

            /// <summary>
            /// 잡음을 상태 변수 필터에 통과시킨다. 중심 주파수 c0 → c1. damp가 작을수록 좁고 "휘파람"처럼, 클수록 넓다.
            /// highpass면 그 주파수 위쪽만 남긴다(하이햇·반짝임).
            /// </summary>
            public void Noise(float start, float dur, float amp, float attack, float decay, float c0, float c1, float damp, bool highpass = false)
            {
                int s0 = (int)(start * Rate), len = (int)(dur * Rate);
                double low = 0, band = 0, ratio = Math.Log(c1 / c0);
                for (int k = 0; k < len; k++)
                {
                    double t = (double)k / Rate;
                    double fc = Math.Min(3500.0, c0 * Math.Exp(ratio * t / dur));
                    double fcoef = 2 * Math.Sin(Math.PI * fc / Rate);
                    double x = Rng.NextDouble() * 2 - 1;
                    low += fcoef * band;
                    double high = x - low - damp * band;
                    band += fcoef * high;
                    double y = highpass ? high : band;
                    double env = t < attack ? t / attack : Math.Exp(-(t - attack) / decay);
                    double tail = Math.Min(1.0, (dur - t) / 0.005);
                    Add(s0 + k, (float)(amp * env * tail * y));
                }
            }

            /// <summary>최대 크기를 peak로 맞춘다. 반복 곡이 아니면 끝 30ms를 줄여 잘린 꼬리가 딸깍거리지 않게 한다.</summary>
            public void Normalize(float peak)
            {
                if (!wrap)
                {
                    int fade = Math.Min(n, (int)(0.03f * Rate));
                    for (int i = 0; i < fade; i++) Data[n - 1 - i] *= (float)i / fade;
                }
                Normalize(Data, peak);
            }

            public static void Normalize(float[] d, float peak)
            {
                float max = 0f;
                foreach (float v in d) max = Math.Max(max, Math.Abs(v));
                if (max < 1e-6f) return;
                float g = peak / max;
                for (int i = 0; i < d.Length; i++) d[i] *= g;
            }
        }
    }
}
