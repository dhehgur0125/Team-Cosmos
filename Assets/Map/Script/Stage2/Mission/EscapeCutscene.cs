/* [ 코드 설명 ] 1층 탈출 성공 엔딩 장면 (약 14초). 탈출선이 떠난 뒤 결과 화면(GameOverScreen)으로 넘어갑니다.
   - 컷 1 격납 베이: 문이 닫히고 엔진이 켜지며 떠오름 → 컷 2 베이 입구를 빠져나옴 → 컷 3 정거장과 행성을 뒤로하고 멀어지며 어두워짐
   - 새 모델 없이 씬에 있는 탈출선(EscapeShip_Discovery)을 직접 움직인다. 방장이 출발을 알리면 모든 대원 PC가 각자 같은 장면을 튼다.
   - 화면이 끊겨도 대원끼리 어긋나지 않게 프레임이 아니라 흐른 시간으로 위치를 정한다. 장면 시간은 아래 상수, 구도는 Shot 함수에서 고친다. */
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using VoidLast.Player;

[DisallowMultipleComponent]
public sealed class EscapeCutscene : MonoBehaviour
{
    const float FadeIn = 0.35f;      // 조작 화면 → 검은 화면
    const float Cut2 = 5.2f;         // 베이 입구 컷
    const float Cut3 = 8.5f;         // 정거장이 보이는 컷
    const float FadeOutAt = 13.4f;   // 어두워지기 시작
    const float End = 14.6f;         // 결과 화면으로
    const float EngineAt = 1.6f, LiftAt = 2.3f, GoAt = 3.6f, Thrust = 9f;
    const float LiftHeight = 9f;     // 탑승 발판을 넘어갈 높이 (m)
    const float BarHeight = 0.105f;  // 위아래 검은 띠 (화면 높이 비율)

    /// <summary>엔딩 장면이 나오는 중인지 (이때는 게임 오버 판단을 미룬다)</summary>
    public static bool IsPlaying { get; private set; }

    Transform _ship;
    Vector3 _home;
    Quaternion _homeRot;
    Action _done;
    float _start;
    int _shot;
    bool _switched, _engineOn, _spaceOn, _fading, _finished;

    Camera _cam;
    ShipHullVisibility _hull;
    RectTransform _barTop, _barBottom;
    Canvas _bars;
    GameSoundLoop _engineSound;
    readonly List<Canvas> _hidden = new List<Canvas>();
    readonly List<Light> _crewLights = new List<Light>();
    readonly List<(Transform t, Vector3 size, bool rear)> _flames = new List<(Transform, Vector3, bool)>();
    readonly List<(Light l, float power)> _engineLights = new List<(Light, float)>();
    readonly List<ParticleSystem> _smoke = new List<ParticleSystem>();
    float _nextHide;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsPlaying = false; }

    /// <summary>장면을 튼다. 끝나면 done을 부른다(결과 화면). boardZone = 배에 탄 대원을 가려낼 구역</summary>
    public static void Play(Transform ship, Transform hatchDevice, Bounds boardZone, Action done)
    {
        if (IsPlaying) return;
        if (ship == null) { done?.Invoke(); return; }
        var c = new GameObject("Escape Cutscene").AddComponent<EscapeCutscene>();
        IsPlaying = true;
        c._ship = ship; c._home = ship.position; c._homeRot = ship.rotation; c._done = done;
        c._start = Time.unscaledTime;
        c.Collect(hatchDevice, boardZone);
        FloorTransition.SetCutscene(true);   // 조작·피해·ESC 메뉴·지도·관전 화면을 막는다 (로비에 오면 풀림)
        ScreenFader.FadeTo(1f, FadeIn);
        Debug.Log("[Ending] 탈출 장면 시작");
    }

    void OnDestroy()
    {
        if (!_finished) IsPlaying = false;   // 도중에 방이 닫혀 로비로 간 경우
        foreach (var c in _hidden) if (c != null) c.enabled = true;   // 씬이 바뀌어도 남는 화면은 되돌린다
    }

    // ------------------------------------------------------------------ 준비
    void Collect(Transform hatchDevice, Bounds boardZone)
    {
        foreach (var t in _ship.GetComponentsInChildren<Transform>())
        {
            if (t.name == "Afterburner" || t.name.StartsWith("Particle_Reactor", StringComparison.Ordinal))
            {
                _flames.Add((t, t.localScale, t.position.z > _home.z + 40f));   // 배 뒤쪽 = 앞으로 미는 엔진
                if (t.TryGetComponent(out ParticleSystem flame)) { var main = flame.main; main.simulationSpace = ParticleSystemSimulationSpace.Local; }   // 빨리 날 때 불꽃이 점선처럼 끊기지 않게
            }
            else if (t.name == "Particle_SmokeEffect" && t.TryGetComponent(out ParticleSystem smoke)) _smoke.Add(smoke);
        }
        foreach (var l in _ship.GetComponentsInChildren<Light>())
            if (l.transform.position.y < _home.y - 6f) _engineLights.Add((l, l.intensity));

        _hatchDevice = hatchDevice;
        _crew = new List<FpsHealth>();
        foreach (var h in FindObjectsByType<FpsHealth>(FindObjectsSortMode.None))
            if (h.isActiveAndEnabled && boardZone.Contains(h.transform.position + Vector3.up)) _crew.Add(h);
    }

    List<FpsHealth> _crew;
    Transform _hatchDevice;

    /// <summary>화면이 검을 때 한 번: 연출 카메라로 바꾸고 탄 대원을 배 안에 있는 것처럼 감춘다</summary>
    void Switch()
    {
        _switched = true;
        var main = Camera.main;
        foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) l.enabled = false;

        var go = new GameObject("Ending Camera") { tag = "MainCamera" };
        go.transform.SetParent(transform, false);
        _cam = go.AddComponent<Camera>();
        if (main != null) _cam.CopyFrom(main);
        _cam.targetTexture = null;
        _cam.nearClipPlane = 0.3f; _cam.farClipPlane = 6000f; _cam.depth = 100f;
        var data = _cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        if (main != null && main.TryGetComponent(out UniversalAdditionalCameraData from))
        {
            data.antialiasing = from.antialiasing; data.antialiasingQuality = from.antialiasingQuality;
            data.renderShadows = from.renderShadows; data.volumeLayerMask = from.volumeLayerMask;
        }
        go.AddComponent<AudioListener>();
        if (main != null) main.enabled = false;
        _hull = FindFirstObjectByType<ShipHullVisibility>();
        if (_hull != null) _hull.targetCamera = _cam;

        foreach (var h in _crew)
        {
            if (h == null) continue;
            foreach (var r in h.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
            _crewLights.AddRange(h.GetComponentsInChildren<Light>(true));
        }
        if (_hatchDevice != null) _hatchDevice.gameObject.SetActive(false);   // 문 위 표시등은 배에 달린 것이 아니라 제자리에 남는다
        foreach (var c in _ship.GetComponentsInChildren<Collider>()) c.enabled = false;   // 2천 개 — 켠 채 움직이면 느리다

        BuildBars();
        _engineSound = GameSounds.Loop(GameSound.ShipEngine, transform, false);
        _engineSound.FadeSeconds = 1.2f;
        ScreenFader.FadeTo(0f, 0.5f);
    }

    // ------------------------------------------------------------------ 진행
    void LateUpdate()
    {
        if (_finished) return;
        float t = Time.unscaledTime - _start;
        if (!_switched)
        {
            if (!ScreenFader.IsBlack && t < FadeIn + 0.3f) return;
            Switch();
        }
        HideHud();
        foreach (var l in _crewLights) if (l != null) l.enabled = false;

        if (!_engineOn && t >= EngineAt)
        {
            _engineOn = true;
            _engineSound.On = true;
            GameSounds.Play2D(GameSound.PowerOn);
        }
        if (!_spaceOn && t >= Cut3)
        {
            _spaceOn = true;
            GameSounds.PlayMusic(GameSound.MusicVictory, 2f);
            _engineSound.FadeSeconds = 5f; _engineSound.On = false;   // 멀어질수록 작아진다
        }
        if (_smoke.Count > 0 && t >= Cut2) { foreach (var s in _smoke) if (s != null) s.Stop(true, ParticleSystemStopBehavior.StopEmitting); _smoke.Clear(); }

        MoveShip(t);
        Shot(t);

        if (!_fading && t >= FadeOutAt) { _fading = true; ScreenFader.FadeTo(1f, End - FadeOutAt - 0.1f); }
        if (t >= End) Finish();
    }

    void Finish()
    {
        _finished = true;
        ScreenFader.Set(1f);   // 결과 화면이 다 나타날 때까지 검게 (GameOverScreen이 지운다)
        Debug.Log("[Ending] 탈출 장면 끝");
        IsPlaying = false;
        _done?.Invoke();
    }

    static float Ease(float t, float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

    /// <summary>앞(-Z)으로 나아간 거리. 컷 3에서는 더 세게 가속한다</summary>
    static float Travel(float t)
    {
        float a = Mathf.Max(0f, Mathf.Min(t, Cut3) - GoAt), d = 0.5f * Thrust * a * a;
        if (t > Cut3) { float b = t - Cut3; d += Thrust * a * b + 0.5f * 45f * b * b; }
        return d;
    }

    Vector3 Offset(float t)
    {
        float away = Mathf.Max(0f, t - Cut3);
        return new Vector3(0f, LiftHeight * Ease(t, LiftAt, Cut2) + 6f * away * away, -Travel(t));
    }

    void MoveShip(float t)
    {
        float lifted = Ease(t, LiftAt, LiftAt + 0.8f);
        var sway = new Vector3(Mathf.Sin(t * 1.3f) * 0.12f, Mathf.Sin(t * 1.9f) * 0.1f, 0f) * lifted;
        _ship.SetPositionAndRotation(_home + Offset(t) + sway,
            _homeRot * Quaternion.Euler(-5f * Ease(t, Cut3 - 1f, Cut3 + 2.5f), 0f, Mathf.Sin(t * 1.1f) * 0.5f * lifted + 9f * Ease(t, Cut3, Cut3 + 3f)));

        float lift = Ease(t, EngineAt, LiftAt + 0.4f), push = Ease(t, GoAt - 0.6f, Cut2 + 0.8f);
        float down = (1f + 0.8f * lift) * Mathf.Lerp(1f, 0.35f, Ease(t, Cut3 - 0.8f, Cut3 + 0.8f));   // 우주로 나가면 아래쪽 엔진은 줄인다
        foreach (var f in _flames) if (f.t != null) f.t.localScale = f.size * (f.rear ? 1f + 2.2f * push : down);
        foreach (var e in _engineLights) if (e.l != null) e.l.intensity = e.power * (1f + 3f * lift);
    }

    /// <summary>컷별 카메라 자리와 바라보는 곳</summary>
    void Shot(float t)
    {
        int shot = t < Cut2 ? 1 : t < Cut3 ? 2 : 3;
        Vector3 ship = _home + Offset(t) + new Vector3(0f, 4f, 16f);   // 배 몸통 가운데
        Vector3 pos, look; float fov, shake;
        if (shot == 1)
        {
            float k = Mathf.InverseLerp(0f, Cut2, t);
            pos = _home + Vector3.Lerp(new Vector3(-3f, -6.2f, -47f), new Vector3(-3f, -5.6f, -42f), k);
            look = _home + new Vector3(0f, 5f + Offset(t).y * 0.9f, 6f - Travel(t));
            fov = 50f; shake = 0.10f * Ease(t, EngineAt, LiftAt);
        }
        else if (shot == 2)
        {
            float k = Mathf.InverseLerp(Cut2, Cut3, t);
            pos = _home + Vector3.Lerp(new Vector3(25f, 17f, -104f), new Vector3(33f, 22f, -112f), k);
            look = Vector3.Lerp(_home + new Vector3(0f, 11f, -36f), ship + new Vector3(0f, 0f, -8f), 0.35f + 0.65f * Ease(k, 0f, 0.6f));
            fov = 52f; shake = 0.16f * Ease(k, 0.2f, 0.8f);
        }
        else
        {
            float k = Mathf.InverseLerp(Cut3, End, t);
            pos = _home + new Vector3(150f, 85f, -364f) + new Vector3(-10f, 6f, -14f) * k;
            look = Vector3.Lerp(_home + new Vector3(0f, 25f, -40f), ship, Ease(k, 0.02f, 0.5f));
            fov = Mathf.Lerp(50f, 38f, Ease(k, 0.35f, 1f)); shake = 0f;
        }
        if (shot != _shot)
        {
            _shot = shot;
            if (_hull != null) { _hull.enabled = false; _hull.enabled = true; }   // 바깥 배경을 기다리지 않고 바로 켠다
        }
        if (shake > 0f)
            pos += new Vector3(Mathf.PerlinNoise(t * 9f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t * 11f) - 0.5f, 0f) * (2f * shake);
        _cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
        _cam.fieldOfView = fov;

        float bar = Ease(t, FadeIn, FadeIn + 0.8f) * BarHeight;
        _barTop.anchorMin = new Vector2(0f, 1f - bar);
        _barBottom.anchorMax = new Vector2(1f, bar);
    }

    // ------------------------------------------------------------------ 화면
    /// <summary>게임 화면 표시(목표·체력·핫바·음성 등)를 끈다. 도중에 새로 켜지는 것도 있어 가끔 다시 본다</summary>
    void HideHud()
    {
        if (Time.unscaledTime < _nextHide) return;
        _nextHide = Time.unscaledTime + 0.25f;
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.enabled || !c.isRootCanvas || c == _bars || c.renderMode == RenderMode.WorldSpace || c.sortingOrder >= 990) continue;   // 990 이상 = 페이드·로딩·결과 화면
            c.enabled = false;
            if (!_hidden.Contains(c)) _hidden.Add(c);
        }
    }

    void BuildBars()
    {
        var go = new GameObject("Bars", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        _bars = go.AddComponent<Canvas>();
        _bars.renderMode = RenderMode.ScreenSpaceOverlay;
        _bars.sortingOrder = 980;
        _barTop = Bar("Top"); _barBottom = Bar("Bottom");
        _barTop.anchorMin = new Vector2(0f, 1f); _barTop.anchorMax = Vector2.one;
        _barBottom.anchorMin = Vector2.zero; _barBottom.anchorMax = new Vector2(1f, 0f);
    }

    RectTransform Bar(string label)
    {
        var img = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        img.transform.SetParent(_bars.transform, false);
        img.color = Color.black; img.raycastTarget = false;
        img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
        return img.rectTransform;
    }
}
