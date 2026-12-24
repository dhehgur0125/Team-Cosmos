/* [ 코드 설명 ] 게임 소리를 내는 창구입니다. 어떤 파일을 쓸지는 GameSoundLibrary(Resources/Audio/GameSounds)에 있습니다.
   - PlayAt: 그 자리에서 나는 소리(follow를 주면 따라다님) / Play2D: 거리와 상관없이 귀에 바로 / Loop: 켜고 끄는 반복 소리 / PlayMusic: 음악 한 곡
   - 짧은 소리는 층을 불러올 때 한 프레임에 하나씩 미리 손질한다(Prepare): 필요한 길이만 자르고, 사람 귀 기준으로 크기를 비슷하게 맞춘다.
     녹음 크기가 파일마다 30배 넘게 달라서 필요하다. 아주 낮은 소리는 키우면서 살짝 찌그러져 작은 스피커에서도 들린다.
   - 거리에 따라 작아지다가 far에서 완전히 안 들린다. */
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class GameSounds
{
    static GameSoundLibrary _library;
    static bool _loaded;
    static GameSoundRunner _runner;
    static readonly Dictionary<AudioClip, AudioClip> _prepared = new Dictionary<AudioClip, AudioClip>();
    static readonly Dictionary<GameSound, int> _lastPick = new Dictionary<GameSound, int>();

    /// <summary>검사용: 소리가 날 때마다 (종류, 위치, 2D 여부)</summary>
    public static event System.Action<GameSound, Vector3, bool> Played;

    /// <summary>검사용: 켜면 소리가 날 때마다 콘솔에 적는다 ([SND] 종류 위치)</summary>
    public static bool LogPlays;

    static void Report(GameSound sound, Vector3 position, bool is2D)
    {
        if (LogPlays) Debug.Log("[SND] " + sound + (is2D ? " 2D" : " " + position.ToString("F1")));
        Played?.Invoke(sound, position, is2D);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _library = null; _loaded = false; _runner = null; Played = null; LogPlays = false;
        _prepared.Clear(); _lastPick.Clear();
    }

    public static GameSoundLibrary Library
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                _library = Resources.Load<GameSoundLibrary>("Audio/GameSounds");
                if (_library == null) Debug.LogWarning("[소리] Resources/Audio/GameSounds가 없어 효과음을 내지 않습니다.");
            }
            return _library;
        }
    }

    static GameSoundRunner Runner
    {
        get
        {
            if (_runner == null && Application.isPlaying)
            {
                var go = new GameObject("Game Sounds");
                Object.DontDestroyOnLoad(go);
                _runner = go.AddComponent<GameSoundRunner>();
            }
            return _runner;
        }
    }

    internal static GameSoundLibrary.Entry Get(GameSound sound)
    {
        var e = Library != null ? Library.Find(sound) : null;
        return e != null && e.on && e.clips != null && e.clips.Length > 0 ? e : null;
    }

    /// <summary>이 소리가 목록에 있고 켜져 있는지</summary>
    public static bool Has(GameSound sound) => Get(sound) != null;

    static AudioClip Pick(GameSoundLibrary.Entry e)
    {
        int n = e.clips.Length, i = n > 1 ? Random.Range(0, n) : 0;
        if (n > 1 && _lastPick.TryGetValue(e.sound, out int last) && i == last) i = (i + 1) % n;   // 같은 소리를 연달아 내지 않는다
        _lastPick[e.sound] = i;
        return e.clips[i];
    }

    /// <summary>그 자리에서 나는 소리. follow를 주면 그 물체를 따라다닌다</summary>
    public static AudioSource PlayAt(GameSound sound, Vector3 position, float volume = 1f, Transform follow = null)
    {
        var e = Get(sound);
        if (e == null || Runner == null || !Runner.Hears(position, e.far)) return null;   // 안 들릴 거리면 틀지 않는다
        var s = Play(sound, volume, 1f);
        if (s == null) return null;
        s.transform.position = position;
        if (follow != null) Runner.Follow(s, follow);
        s.Play();
        Report(sound, position, false);
        return s;
    }

    /// <summary>어디에 있든 같은 크기로 들리는 소리</summary>
    public static AudioSource Play2D(GameSound sound, float volume = 1f)
    {
        var s = Play(sound, volume, 0f);
        if (s == null) return null;
        s.Play();
        Report(sound, Vector3.zero, true);
        return s;
    }

    static AudioSource Play(GameSound sound, float volume, float spatial)
    {
        var e = Get(sound);
        if (e == null || volume <= 0f || Runner == null) return null;
        var clip = Ready(e, Pick(e));
        if (clip == null) return null;
        var s = Runner.Take();
        Setup(s, e, clip, spatial, AudioCategory.Effects);
        s.volume = e.volume * volume;
        s.pitch = 1f + Random.Range(-e.pitchRandom, e.pitchRandom);
        s.loop = false;
        return s;
    }

    internal static void Setup(AudioSource s, GameSoundLibrary.Entry e, AudioClip clip, float spatial, AudioCategory category)
    {
        s.clip = clip;
        s.spatialBlend = spatial;
        s.dopplerLevel = 0f;
        s.spread = 20f;
        s.rolloffMode = AudioRolloffMode.Custom;
        s.minDistance = e.near;
        s.maxDistance = Mathf.Max(e.near + 0.5f, e.far);
        s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Curve(e.near / s.maxDistance));
        s.outputAudioMixerGroup = GameAudio.Group(category);
    }

    static AnimationCurve Curve(float near)
    {
        const int n = 8;
        var keys = new Keyframe[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n;
            keys[i] = new Keyframe(Mathf.Lerp(near, 1f, t), (1f - t) * (1f - t));
        }
        var curve = new AnimationCurve(keys);
        for (int i = 0; i <= n; i++) curve.SmoothTangents(i, 0f);
        return curve;
    }

    /// <summary>켜고 끄는 반복 소리. 처음 부를 때 만들어지고, 부모와 함께 사라진다</summary>
    public static GameSoundLoop Loop(GameSound sound, Transform parent, bool is3D = true, AudioCategory category = AudioCategory.Effects, int clipIndex = 0)
    {
        var go = new GameObject("Loop " + sound);
        go.transform.SetParent(parent, false);
        var loop = go.AddComponent<GameSoundLoop>();
        loop.Init(sound, clipIndex, is3D, category);
        return loop;
    }

    // ------------------------------------------------------------------ 음악 (한 번에 한 곡, 씬이 바뀌어도 유지)

    public static GameSound? Music => _runner != null ? _runner.MusicNow : null;
    public static void PlayMusic(GameSound sound, float fadeSeconds = 1.5f) { if (Runner != null) Runner.StartMusic(sound, fadeSeconds); }
    public static void StopMusic(float fadeSeconds = 2f) { if (_runner != null) _runner.EndMusic(fadeSeconds); }
    /// <summary>이 곡이 나오고 있을 때만 끈다</summary>
    public static void StopMusic(GameSound only, float fadeSeconds) { if (Music == only) StopMusic(fadeSeconds); }

    // ------------------------------------------------------------------ 손질 (자르기 + 크기 맞추기)

    internal static AudioClip Ready(GameSoundLibrary.Entry e, AudioClip clip)
    {
        if (clip == null || e.stream) return clip;
        if (_prepared.TryGetValue(clip, out var done) && done != null) return done;
        return _prepared[clip] = Prepare(clip, e.seconds) ?? clip;
    }

    /// <summary>층을 불러올 때: 짧은 소리를 한 프레임에 하나씩 미리 손질한다</summary>
    public static void Warm() { if (Runner != null) Runner.StartCoroutine(WarmAll()); }

    static IEnumerator WarmAll()
    {
        if (Library == null) yield break;
        foreach (var e in Library.entries)
        {
            if (e == null || !e.on || e.stream || e.clips == null) continue;
            foreach (var c in e.clips)
            {
                if (c == null || _prepared.TryGetValue(c, out var done) && done != null) continue;
                Ready(e, c);
                yield return null;
            }
        }
    }

    const float TargetLoudness = 0.16f;   // 가장 큰 0.3초의 크기 (약 -16dB)
    const float MaxPeak = 3.2f;           // 이보다 크게 키우지 않는다 (넘는 부분은 부드럽게 눌림)

    static AudioClip Prepare(AudioClip source, float seconds)
    {
        if (source.loadType == AudioClipLoadType.Streaming) return null;
        if (source.loadState != AudioDataLoadState.Loaded && !source.LoadAudioData()) return null;
        int channels = source.channels, rate = source.frequency;
        int frames = seconds > 0f ? Mathf.Min(source.samples, (int)(seconds * rate)) : source.samples;
        var raw = new float[frames * channels];
        if (!source.GetData(raw, 0)) return null;

        var data = new float[frames];
        float peak = 0f;
        for (int i = 0, k = 0; i < frames; i++)
        {
            float v = 0f;
            for (int c = 0; c < channels; c++) v += raw[k++];
            v /= channels;
            data[i] = v;
            if (v > peak) peak = v; else if (-v > peak) peak = -v;
        }
        if (peak < 1e-5f) return null;

        // 귀는 아주 낮은 소리를 작게 듣는다 → 150Hz 아래를 덜어 내고 크기를 잰다
        float a = Mathf.Exp(-2f * Mathf.PI * 150f / rate), low1 = 0f, low2 = 0f;
        int window = Mathf.Max(1, Mathf.Min(frames, (int)(rate * 0.3f))), step = Mathf.Max(1, window / 3);
        var energy = new float[frames / step + 1];
        for (int i = 0; i < frames; i++)
        {
            low1 = (1f - a) * data[i] + a * low1; float h = data[i] - low1;
            low2 = (1f - a) * h + a * low2; h -= low2;
            energy[i / step] += h * h;
        }
        float loudest = 0f;
        for (int i = 0; i < energy.Length; i++)
        {
            float sum = 0f;
            for (int j = i; j < i + 3 && j < energy.Length; j++) sum += energy[j];
            if (sum > loudest) loudest = sum;
        }
        float loudness = Mathf.Sqrt(loudest / window);
        float gain = Mathf.Min(TargetLoudness / Mathf.Max(1e-5f, loudness), MaxPeak / peak);

        bool cut = frames < source.samples;
        int fade = cut ? Mathf.Min(frames, (int)(rate * Mathf.Min(0.25f, seconds * 0.4f))) : 0;
        for (int i = 0; i < frames; i++)
        {
            float v = data[i] * gain, m = v < 0f ? -v : v;
            if (m > 0.6f) { v = (v < 0f ? -1f : 1f) * (0.6f + 0.38f * (1f - Mathf.Exp(-(m - 0.6f) / 0.38f))); }   // 큰 부분은 부드럽게 눌러 깨지지 않게
            if (fade > 0 && i >= frames - fade) v *= (float)(frames - i) / fade;
            data[i] = v;
        }
        var clip = AudioClip.Create(source.name + " (game)", frames, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}

/// <summary>GameSounds의 소리통: 일회용 AudioSource 돌려쓰기, 따라다니기, 음악 페이드</summary>
[DisallowMultipleComponent]
public sealed class GameSoundRunner : MonoBehaviour
{
    const int MaxSources = 40;
    readonly List<AudioSource> _pool = new List<AudioSource>();
    readonly Dictionary<AudioSource, Transform> _follow = new Dictionary<AudioSource, Transform>();
    readonly List<AudioSource> _done = new List<AudioSource>();
    int _next;

    AudioSource _music, _oldMusic;
    float _musicVolume, _musicSpeed = 1f;
    public GameSound? MusicNow { get; private set; }

    public AudioSource Take()
    {
        foreach (var s in _pool) if (!s.isPlaying) { _follow.Remove(s); return s; }
        if (_pool.Count < MaxSources) return Make("One Shot");
        _next = (_next + 1) % _pool.Count;   // 너무 많으면 오래된 것을 끊는다
        var old = _pool[_next];
        old.Stop(); _follow.Remove(old);
        return old;
    }

    AudioSource Make(string label)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        _pool.Add(s);
        return s;
    }

    public void Follow(AudioSource s, Transform t) => _follow[s] = t;

    AudioListener _listener;
    float _nextListener;
    /// <summary>듣는 귀(내 카메라, 죽으면 관전 카메라)에서 들리는 거리인지. 따라오는 소리를 생각해 5m 여유</summary>
    public bool Hears(Vector3 position, float far)
    {
        if (_listener == null || !_listener.isActiveAndEnabled || Time.unscaledTime >= _nextListener)
        {
            _nextListener = Time.unscaledTime + 1f;
            _listener = null;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude)) if (l.isActiveAndEnabled) { _listener = l; break; }
        }
        return _listener == null || (_listener.transform.position - position).sqrMagnitude <= (far + 5f) * (far + 5f);
    }

    void LateUpdate()
    {
        _done.Clear();
        foreach (var p in _follow)
        {
            if (p.Value == null || !p.Key.isPlaying) _done.Add(p.Key);
            else p.Key.transform.position = p.Value.position;
        }
        foreach (var s in _done) _follow.Remove(s);

        float step = _musicSpeed * Time.unscaledDeltaTime;
        if (_oldMusic != null)
        {
            _oldMusic.volume = Mathf.MoveTowards(_oldMusic.volume, 0f, step);
            if (_oldMusic.volume <= 0f) { Destroy(_oldMusic.gameObject); _oldMusic = null; }
        }
        if (_music != null) _music.volume = Mathf.MoveTowards(_music.volume, _musicVolume, step);
    }

    public void StartMusic(GameSound sound, float fade)
    {
        if (MusicNow == sound) return;
        EndMusic(fade);
        var e = GameSounds.Get(sound);
        if (e == null) return;
        var go = new GameObject("Music " + sound);
        go.transform.SetParent(transform, false);
        _music = go.AddComponent<AudioSource>();
        GameSounds.Setup(_music, e, e.clips[0], 0f, AudioCategory.Music);
        _music.loop = true;
        _music.priority = 0;
        _music.volume = 0f;
        _musicVolume = e.volume;
        _musicSpeed = 1f / Mathf.Max(0.05f, fade);
        _music.Play();
        MusicNow = sound;
    }

    public void EndMusic(float fade)
    {
        MusicNow = null;
        _musicSpeed = 1f / Mathf.Max(0.05f, fade);
        if (_music == null) return;
        if (_oldMusic != null) Destroy(_oldMusic.gameObject);
        _oldMusic = _music; _music = null;
    }
}

/// <summary>켜고 끄는 반복 소리 (GameSounds.Loop가 만든다). On을 바꾸면 서서히 커지고 작아진다</summary>
[DisallowMultipleComponent]
public sealed class GameSoundLoop : MonoBehaviour
{
    public bool On;
    public float FadeSeconds = 0.4f;
    AudioSource _source;
    GameSoundLibrary.Entry _entry;
    int _clip;
    bool _is3D;
    AudioCategory _category;
    float _level;

    public AudioSource Source => _source;

    internal void Init(GameSound sound, int clipIndex, bool is3D, AudioCategory category)
    {
        _entry = GameSounds.Get(sound); _clip = clipIndex; _is3D = is3D; _category = category;
        if (_entry == null || _clip >= _entry.clips.Length) enabled = false;
    }

    void Update()
    {
        _level = Mathf.MoveTowards(_level, On ? 1f : 0f, Time.deltaTime / Mathf.Max(0.02f, FadeSeconds));
        if (_level <= 0f) { if (_source != null && _source.isPlaying) _source.Stop(); return; }
        if (_source == null)
        {
            var clip = GameSounds.Ready(_entry, _entry.clips[_clip]);
            if (clip == null) { enabled = false; return; }
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            GameSounds.Setup(_source, _entry, clip, _is3D ? 1f : 0f, _category);
            _source.loop = true;
        }
        _source.volume = _entry.volume * _level;
        if (!_source.isPlaying) { _source.time = Random.Range(0f, _source.clip.length * 0.9f); _source.Play(); }
    }
}
