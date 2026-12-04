using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Музыка. Если задан клип — играет его по кругу. Если нет — встроенный эмбиент-синтезатор
    /// (заглушка, пока нет настоящей музыки): мягкие аккорды Am9 → Fmaj7 → Cmaj9 → G6 с плавной сменой,
    /// низкий гул и редкие «колокольчики» пентатоникой с эхом. Громкость — GameSettings.MusicVolume.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class MusicPlayer : MonoBehaviour
    {
        [Tooltip("Своя музыка (зациклится). Пусто — встроенный эмбиент.")]
        [SerializeField] private AudioClip music;
        [SerializeField, Range(0f, 1f)] private float volume = 0.6f;
        [SerializeField] private float fadeInTime = 4f;

        private AudioSource _source;
        private float _fade;
        private volatile float _gain;
        private bool _synth;

        // --- Синтезатор (работает в аудиопотоке: только простая математика)
        private const int TableSize = 4096;
        private const float ChordSeconds = 9f;
        private const float Crossfade = 3f;
        private const int MaxBells = 6;

        private static readonly float[][] Chords =
        {
            new[] { 110.00f, 164.81f, 196.00f, 246.94f, 261.63f }, // Am9
            new[] { 87.31f, 130.81f, 164.81f, 220.00f, 329.63f },  // Fmaj7
            new[] { 130.81f, 196.00f, 246.94f, 293.66f, 329.63f }, // Cmaj9
            new[] { 98.00f, 146.83f, 220.00f, 246.94f, 293.66f },  // G6/9
        };

        private static readonly float[] Pentatonic = { 440f, 523.25f, 587.33f, 659.25f, 783.99f, 880f, 1046.5f };

        private float[] _sine;
        private int _sampleRate = 48000;
        private long _sample;
        private readonly double[] _padPhase = new double[4 * 5 * 3];
        private readonly double[] _subPhase = new double[4];
        private readonly double[] _bellPhase = new double[MaxBells];
        private readonly float[] _bellFreq = new float[MaxBells];
        private readonly float[] _bellAge = new float[MaxBells];
        private readonly float[] _bellAmp = new float[MaxBells];
        private float[] _delayL, _delayR;
        private int _delayIndexL, _delayIndexR;
        private long _nextBell;
        private uint _rng = 0x9E3779B9u;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.priority = 0;

            _synth = music == null;
            _sampleRate = AudioSettings.outputSampleRate;

            _sine = new float[TableSize];
            for (int i = 0; i < TableSize; i++)
                _sine[i] = Mathf.Sin(i * Mathf.PI * 2f / TableSize);

            _delayL = new float[Mathf.Max(1, (int)(_sampleRate * 0.42f))];
            _delayR = new float[Mathf.Max(1, (int)(_sampleRate * 0.57f))];
            _nextBell = _sampleRate * 2;
            for (int i = 0; i < MaxBells; i++)
                _bellAge[i] = 99f;
        }

        private void Start()
        {
            if (_synth)
            {
                // Тихий стерео-клип, чтобы источник «играл», а звук рисуем в OnAudioFilterRead
                _source.clip = AudioClip.Create("Silence", _sampleRate, 2, _sampleRate, false);
                _source.volume = 1f;
            }
            else
            {
                _source.clip = music;
            }
            _source.Play();
        }

        private void Update()
        {
            _fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeInTime));
            float gain = volume * GameSettings.MusicVolume * _fade;
            if (_synth)
                _gain = gain;
            else
                _source.volume = gain;
        }

        private float Sin(double phase) => _sine[(int)(phase * TableSize) & (TableSize - 1)];

        private float NextRandom()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / (float)0x1000000;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (!_synth || _sine == null)
                return;

            float gain = _gain;
            double dt = 1.0 / _sampleRate;
            int frames = data.Length / channels;

            for (int f = 0; f < frames; f++)
            {
                double t = _sample * dt;
                int chordIndex = (int)(t / ChordSeconds) % Chords.Length;
                int previousIndex = (chordIndex + Chords.Length - 1) % Chords.Length;
                float local = (float)(t % ChordSeconds);
                float current = local < Crossfade ? local / Crossfade : 1f;
                float previous = (t >= ChordSeconds && local < Crossfade) ? 1f - current : 0f;

                float left = 0f, right = 0f;
                Pad(chordIndex, current, t, dt, ref left, ref right);
                if (previous > 0f)
                    Pad(previousIndex, previous, t, dt, ref left, ref right);

                // Колокольчики
                if (_sample >= _nextBell)
                {
                    TriggerBell();
                    _nextBell = _sample + (long)(_sampleRate * (1.6f + NextRandom() * 3.2f));
                }

                float bells = 0f;
                for (int b = 0; b < MaxBells; b++)
                {
                    if (_bellAge[b] > 6f)
                        continue;
                    float env = _bellAmp[b] * Mathf.Exp(-2.4f * _bellAge[b]) * Mathf.Min(1f, _bellAge[b] * 400f);
                    double p = _bellPhase[b];
                    bells += env * (Sin(p) + 0.25f * Sin(p * 2.0) + 0.1f * Sin(p * 3.01));
                    _bellPhase[b] = (p + _bellFreq[b] * dt) % 1.0;
                    _bellAge[b] += (float)dt;
                }

                // Эхо (пинг-понг) для колокольчиков и немного для пэда
                float send = bells + (left + right) * 0.15f;
                float echoL = _delayL[_delayIndexL];
                float echoR = _delayR[_delayIndexR];
                _delayL[_delayIndexL] = send * 0.5f + echoR * 0.38f;
                _delayR[_delayIndexR] = send * 0.5f + echoL * 0.38f;
                _delayIndexL = (_delayIndexL + 1) % _delayL.Length;
                _delayIndexR = (_delayIndexR + 1) % _delayR.Length;

                left += bells + echoL * 0.4f;
                right += bells + echoR * 0.4f;

                left = SoftClip(left * gain);
                right = SoftClip(right * gain);

                if (channels >= 2)
                {
                    data[f * channels] = left;
                    data[f * channels + 1] = right;
                    for (int c = 2; c < channels; c++)
                        data[f * channels + c] = 0f;
                }
                else
                {
                    data[f] = (left + right) * 0.5f;
                }

                _sample++;
            }
        }

        private void Pad(int chord, float weight, double t, double dt, ref float left, ref float right)
        {
            var notes = Chords[chord];
            for (int n = 0; n < notes.Length; n++)
            {
                int baseIndex = (chord * 5 + n) * 3;
                float freq = notes[n];
                float tremolo = 1f + 0.15f * Sin((t * 0.1 + n * 0.21) % 1.0);
                double p0 = _padPhase[baseIndex], p1 = _padPhase[baseIndex + 1], p2 = _padPhase[baseIndex + 2];
                float voice = (Sin(p0) + Sin(p1) + 0.12f * Sin(p2)) * 0.035f * tremolo * weight;
                _padPhase[baseIndex] = (p0 + freq * dt) % 1.0;
                _padPhase[baseIndex + 1] = (p1 + freq * 1.004 * dt) % 1.0;
                _padPhase[baseIndex + 2] = (p2 + freq * 2.0 * dt) % 1.0;

                float pan = (n % 2 == 0 ? -0.3f : 0.3f) * (n / 4f + 0.5f);
                left += voice * (1f - pan);
                right += voice * (1f + pan);
            }

            // Низкий гул на основном тоне
            double sp = _subPhase[chord];
            float sub = Sin(sp) * 0.08f * weight;
            _subPhase[chord] = (sp + notes[0] * 0.5 * dt) % 1.0;
            left += sub;
            right += sub;
        }

        private void TriggerBell()
        {
            int slot = 0;
            float oldest = -1f;
            for (int b = 0; b < MaxBells; b++)
            {
                if (_bellAge[b] > oldest)
                {
                    oldest = _bellAge[b];
                    slot = b;
                }
            }

            _bellFreq[slot] = Pentatonic[(int)(NextRandom() * Pentatonic.Length) % Pentatonic.Length];
            _bellAmp[slot] = 0.05f + NextRandom() * 0.05f;
            _bellAge[slot] = 0f;
            _bellPhase[slot] = 0.0;
        }

        private static float SoftClip(float x) => x / (1f + Mathf.Abs(x));
    }
}
