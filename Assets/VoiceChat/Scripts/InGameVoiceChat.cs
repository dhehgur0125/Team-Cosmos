using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Services.Multiplayer;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.UI;
using VoidLast.Player;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Stage2 멀티플레이 음성 채팅.
///  - 근거리 음성: Vivox 3D 채널. 내 카메라 위치를 계속 알려서 가까운 대원끼리만 들린다 (멀어질수록 작아짐).
///  - 무전기: 무전기 아이템을 가지고 있으면 무전 채널에 들어가 다른 대원의 무전을 듣는다.
///            무전기를 가지고 있으면 손에 무엇을 들었든(총·주사기·맨손) V를 누르고 있는 동안 무전 채널에 말한다.
///            (무전기를 손에 들고 있을 때는 좌클릭으로도 송신)
///            무전으로 말하는 동안 무전기를 가진 대원에게는 무전으로, 바로 옆(radioVoiceNearDistance) 대원에게는 육성으로 들린다.
///            그보다 멀리 있는 대원에게는 그 사람의 육성을 내 쪽에서 꺼서, 무전기가 없으면 무전 내용이 들리지 않는다.
///            새어 나감 방지: V를 누르면 먼저 '무전 중' 신호를 보내고 무전 채널로만 말하다가, 신호가 다른 대원에게 도착할 만큼
///            (네트워크 왕복 시간 기준) 기다린 뒤에 육성(근거리 채널)을 함께 켠다. 그래서 멀리 있는 대원이 음소거하기 전에 목소리가 새지 않는다.
///  - M: 내 마이크 끄기/켜기
///  - 내 대원이 죽으면 무전 채널에서 나가고, 죽은 대원끼리만 들리는 사망자 채널에만 말한다 (살아있는 대원에게는 안 들림).
///    근거리 채널에는 듣기만 하며 남아서, 관전 중인 대원의 머리 위치에서 듣는다 → 관전 대상의 목소리(와 그 주변 소리)가 들린다.
/// 화면 오른쪽 위에 음성 상태 HUD를 그린다.
/// </summary>
[DisallowMultipleComponent]
public sealed class InGameVoiceChat : MonoBehaviour
{
    [Header("근거리 음성 (Vivox 3D)")]
    [Tooltip("이 거리(m)보다 멀면 들리지 않음")]
    [Min(5)] public int audibleDistance = 28;
    [Tooltip("이 거리(m) 안에서는 원래 크기로 들림")]
    [Min(1)] public int conversationalDistance = 3;
    [Range(0.1f, 3f)] public float fadeIntensity = 1f;
    [Tooltip("무전으로 말하는 대원의 육성이 들리는 거리(m). 이보다 멀면 무전기가 있어야 들림")]
    [Min(0.5f)] public float radioVoiceNearDistance = 4f;
    public AudioFadeModel fadeModel = AudioFadeModel.InverseByDistance;

    [Header("UI")]
    public TMP_FontAsset font;
    [Tooltip("무전 송신 시작/종료 효과음 볼륨")]
    [Range(0, 1)] public float radioClickVolume = 0.35f;

    VoiceChatService _voice;
    FpsNetworkPlayer _player;
    FpsRadioView _radioView;
    bool _entered, _radioJoined, _transmitting, _wantRadio, _dead;
    float _radioToggleAt, _nextPosition, _nextHud, _meter;
    readonly List<string> _speakers = new List<string>();
    readonly HashSet<string> _nearMuted = new HashSet<string>();   // 무전 중이라 내 쪽에서 육성을 끈 대원
    bool _nearPending;      // 무전 시작 직후: 육성(근거리)은 아직 끈 상태
    float _nearOnAt;
    GameObject _listenPoint;   // 죽은 뒤 근거리 음성을 듣는 자리 (관전 대상 머리)
    // 음성 어그로 (개편 4단계): 내 말소리 크기 단계를 재서 방장에게 보낸다
    float _nextVoiceReport, _voiceShownUntil;
    VoidLast.Monster.VoiceNoise.Level _voiceLevel;
    AudioSource _sfx;
    AudioClip _clickOn, _clickOff;

    // HUD
    Image _dot;
    TMP_Text _mode, _sub, _mic, _speakingText, _hint;
    Image[] _meterSegs;

    async void Start()
    {
        _voice = VoiceChatService.Instance;
        // 무전으로 들리는 다른 대원 목소리에만 무전기 음질(치지직)을 입힌다 (근거리 육성은 그대로)
        if (GetComponent<RadioVoiceEffect>() == null) gameObject.AddComponent<RadioVoiceEffect>();
        BuildHud();
        BuildSounds();
        SetHud("음성 연결 중...", "Vivox에 로그인하는 중", new Color(0.99f, 0.88f, 0.28f));

        string key = FindSessionId(_voice.SessionKey);
        // 앞 층에서 무전 채널에 들어가 있었으면 그 상태로 시작한다 (무전기를 잃었으면 UpdateRadioChannel이 나간다)
        _radioJoined = _wantRadio = _voice.IsWanted(_voice.RadioChannel);
        // 죽은 채로 다음 층에 내려왔으면 근거리 채널에 다시 들어가지 않고 사망자 채널로 바로
        if (FloorCarryOver.Pending && FloorCarryOver.HasPlayerState && FloorCarryOver.Dead && !string.IsNullOrEmpty(_voice.SessionKey))
        {
            _dead = true;
            _radioJoined = _wantRadio = false;   // 사망자는 무전 채널에서 나간다 → 구출되면 무전기가 있을 때 다시 들어감
            await _voice.EnterDeadAsync(NearProperties());
            _entered = true;
            return;
        }
        await _voice.EnterGameAsync(key, NearProperties());
        if (_radioJoined && !_voice.IsWanted(_voice.RadioChannel)) _radioJoined = false;   // 방이 바뀌어 채널을 모두 나왔으면 다시 들어간다
        _entered = true;
    }

    Task _voiceTransition;
    float _reviveCheckUntil, _nextReviveCheck;

    /// <summary>죽음·부활 음성 전환은 앞의 전환이 끝난 뒤 차례로 한다 (빨리 죽었다 살아나도 순서가 꼬이지 않게)</summary>
    async Task ChainVoice(Func<Task> next)
    {
        var prev = _voiceTransition;
        if (prev != null) { try { await prev; } catch (Exception e) { Debug.LogWarning("[Voice] 앞 전환 경고: " + e.Message); } }
        try { await next(); } catch (Exception e) { Debug.LogWarning("[Voice] 음성 전환 경고: " + e.Message); }
    }

    /// <summary>
    /// 고치에서 살아났을 때 (2026-12-07): 살아난 대원에게 살아 있던 동료의 근거리 목소리가 안 들리던 문제(무전은 정상).
    /// 내 쪽에서 꺼 둔 목소리를 모두 켜고, 근거리 채널을 나갔다가 새로 들어간 뒤, 바로 내 머리 위치를 알린다. 몇 초 동안 상태를 확인한다.
    /// </summary>
    async Task OnRevivedAsync()
    {
        if (_dead) return;   // 그사이 다시 죽음
        foreach (var id in _nearMuted) _voice.SetLocalMute(_voice.NearChannel, id, false);
        _nearMuted.Clear();
        _voice.UnmuteAllLocal(_voice.NearChannel);
        if (_listenPoint != null) { Destroy(_listenPoint); _listenPoint = null; }
        await _voice.LeaveDeadAsync(NearProperties());
        if (_dead || _player == null) return;
        _voice.UnmuteAllLocal(_voice.NearChannel);
        _nextPosition = 0f;
        _voice.Set3DPosition(_player.ViewCamera != null ? _player.ViewCamera.gameObject : _player.gameObject, _voice.NearChannel);
        _reviveCheckUntil = Time.unscaledTime + 6f;
        Debug.Log("[Voice] 살아남: 근거리 채널 새로 들어감 (" + (_voice.IsInChannel(_voice.NearChannel) ? "들어가 있음" : "아직 없음") + ")");
    }

    Channel3DProperties NearProperties() => new Channel3DProperties(audibleDistance, Mathf.Min(conversationalDistance, audibleDistance - 1), fadeIntensity, fadeModel);

    /// <summary>
    /// 음성 채널 이름에 쓸 방 ID: 지금 들어가 있는 방(세션)을 우선한다. 음성 쪽에 기억된 방이 실제로 들어가 있는 방이면 그대로.
    /// (기억된 값이 예전 방이면 방장·참가자가 서로 다른 채널에 들어가 아무 소리도 안 들린다)
    /// 주의: MultiplayerService.Sessions의 키는 방 ID가 아니라 PC마다 다른 '세션 종류' 이름이다 → 반드시 값의 Id를 쓴다.
    /// (예전엔 키를 써서, 기억된 방이 없을 때(다시 참가·게임 재시작) 혼자 다른 채널에 들어가 근거리·무전이 모두 안 들렸다)
    /// </summary>
    static string FindSessionId(string remembered)
    {
        string first = null, seen = "";
        try
        {
            foreach (var kv in MultiplayerService.Instance.Sessions)
            {
                string id = kv.Value?.Id;
                seen += kv.Key + "→" + (id ?? "null") + "(" + kv.Value?.State + ") ";
                if (string.IsNullOrEmpty(id)) continue;
                if (id == remembered) return id;
                if (first == null) first = id;
            }
        }
        catch (System.Exception e) { seen += "오류 " + e.Message; }
        if (first != null) return first;
        if (!string.IsNullOrEmpty(remembered)) return remembered;
        // 다시 참가 표에 적힌 방 ID (게임을 껐다 켜서 다시 참가했을 때)
        if (Rejoin.TryLoadTicket(out var ticket) && !string.IsNullOrEmpty(ticket.sessionId))
        {
            Debug.Log("[Voice] 들어가 있는 방 정보가 없어 다시 참가 표의 방 ID를 씀: " + ticket.sessionId + " (보인 방: " + seen + ")");
            return ticket.sessionId;
        }
        Debug.LogWarning("[Voice] 음성 채널에 쓸 방 ID를 찾지 못함: " + seen);
        return "";
    }

    void OnDestroy()
    {
        if (_voice != null && VoiceChatService.Exists)
        {
            // 무전 때문에 내 쪽에서 꺼 둔 목소리는 다시 켜 둔다 (다음 씬에서 기억하지 못하므로)
            foreach (var id in _nearMuted) _voice.SetLocalMute(_voice.NearChannel, id, false);
            _nearMuted.Clear();
            // 아래층으로 이동하는 중이면 채널을 그대로 유지한다 (다음 층 씬에서 이어서 사용)
            if (!FloorCarryOver.Transitioning)
            {
                _ = _voice.LeaveAsync(_voice.NearChannel);
                _ = _voice.LeaveAsync(_voice.RadioChannel);
                _ = _voice.LeaveAsync(_voice.DeadChannel);
            }
        }
        if (_player != null) _player.SetRadioTalking(false);
        if (_listenPoint != null) Destroy(_listenPoint);
    }

    void OnApplicationFocus(bool focus)
    {
        if (!focus && _transmitting) SetTransmitting(false);
    }

    void Update()
    {
        if (_voice == null) return;
        if (_player == null)
        {
            _player = FpsNetworkPlayer.Local;
            if (_player != null) _radioView = _player.GetComponent<FpsRadioView>();
        }

        // M: 마이크 끄기/켜기
        if (KeyDown(KeyM) && CursorLocked()) _voice.SetMicMuted(!_voice.MicMuted);

        // 죽으면 사망자 채널로 (한 번만)
        if (_player != null && _entered && !_dead && _player.Health != null && _player.Health.IsDead)
        {
            _dead = true;
            if (_transmitting) SetTransmitting(false);
            _radioJoined = false; _wantRadio = false;
            _voiceTransition = ChainVoice(() => _voice.EnterDeadAsync(NearProperties()));
        }
        // 고치에서 구출되면 근거리 채널로 돌아간다 (근거리 채널은 새로 들어간다, OnRevivedAsync)
        else if (_player != null && _entered && _dead && _player.Health != null && !_player.Health.IsDead)
        {
            _dead = false;
            _voiceTransition = ChainVoice(OnRevivedAsync);
        }
        if (_player != null && _entered && !_dead && Time.unscaledTime < _reviveCheckUntil && Time.unscaledTime >= _nextReviveCheck)
        {
            // 살아난 뒤 몇 초 동안: 근거리 채널에 실제로 들어가 있는지·말하는 채널이 맞는지 확인한다 (빠졌으면 서비스가 다시 들어감)
            _nextReviveCheck = Time.unscaledTime + 1f;
            if (!_voice.IsInChannel(_voice.NearChannel)) Debug.LogWarning("[Voice] 살아난 뒤 근거리 채널에 아직 없음 → 다시 들어가는 중");
            else _voice.Set3DPosition(_player.ViewCamera != null ? _player.ViewCamera.gameObject : _player.gameObject, _voice.NearChannel);
        }

        if (_player != null && _entered && !_dead)
        {
            var inv = _player.Inventory;
            bool alive = inv != null && inv.IsAlive;
            // 개편(2026-12-03): 무전은 모든 대원의 기본 기능 (무전기 아이템 없음, V를 누르는 동안 송신)
            bool hasRadio = inv != null;
            bool radioInHand = false;

            // 층에 막 도착해 아이템을 되돌리는 중에는 무전기가 잠깐 없는 것처럼 보이므로 채널을 건드리지 않는다
            if (!FloorCarryOver.Pending) UpdateRadioChannel(hasRadio);

            bool pttHeld = CursorLocked() && (KeyHeld(KeyV) || (radioInHand && _player.PlayerInput != null && _player.PlayerInput.AttackHeld));
            // 무전 채널에 실제로 들어가 있을 때만 무전으로 말한다
            // (예전엔 '들어가려고 함'만 보고 송신을 바꿔서, 채널에 못 들어갔으면 V를 누르는 동안 아무 데도 말이 안 나갔다)
            bool wantTx = alive && hasRadio && _radioJoined && pttHeld && _voice.IsInChannel(_voice.RadioChannel);
            if (wantTx != _transmitting) SetTransmitting(wantTx);
            // 무전 신호가 다른 대원에게 도착했을 시간이 지나면 육성도 함께 내보낸다
            if (_transmitting && _nearPending && Time.unscaledTime >= _nearOnAt)
            {
                _nearPending = false;
                _voice.SetTransmission(TransmissionMode.All);
            }

            // 3D 위치: 내 머리(카메라)를 말하는 위치이자 듣는 위치로
            if (Time.unscaledTime >= _nextPosition)
            {
                _nextPosition = Time.unscaledTime + 0.1f;
                var cam = _player.ViewCamera;
                _voice.Set3DPosition(cam != null ? cam.gameObject : _player.gameObject, _voice.NearChannel);
            }

            UpdateRadioVoiceMutes(MyHead());

            // 음성 어그로: 0.5초마다 내 말소리 크기를 재서 방장에게 (방장이 내 자리에서 몬스터용 소리를 만든다)
            if (Time.unscaledTime >= _nextVoiceReport)
            {
                _nextVoiceReport = Time.unscaledTime + GameBalance.Current.voiceReportInterval;
                _voiceLevel = alive ? MeasureVoice() : VoidLast.Monster.VoiceNoise.Level.None;
                if (_voiceLevel != VoidLast.Monster.VoiceNoise.Level.None)
                {
                    _player.ReportVoice(_voiceLevel);
                    _voiceShownUntil = Time.unscaledTime + 1.2f;
                }
            }
        }
        else if (_player != null && _entered && _dead)
        {
            // 죽은 뒤: 근거리 채널에서 듣기만 한다. 듣는 위치 = 관전 중인 대원의 머리 (관전 전이면 내 몸 자리)
            Vector3 ear = ListenPosition(out Quaternion facing);
            if (Time.unscaledTime >= _nextPosition)
            {
                _nextPosition = Time.unscaledTime + 0.1f;
                if (_listenPoint == null) _listenPoint = new GameObject("Voice Listen Point (Spectator)") { hideFlags = HideFlags.HideInHierarchy };
                _listenPoint.transform.SetPositionAndRotation(ear, facing);
                _voice.Set3DPosition(_listenPoint, _voice.NearChannel);
            }
            UpdateRadioVoiceMutes(ear);
        }

        UpdateHud();
    }

    /// <summary>
    /// 지금 내 말소리 크기 단계. Vivox가 "말하는 중"으로 볼 때만 (키보드·숨소리 무시), 마이크를 껐으면 없음.
    /// 근거리 대화와 무전 송신 모두 같은 크기로 잰다. 설정 창의 마이크 감도를 곱한다.
    /// </summary>
    VoidLast.Monster.VoiceNoise.Level MeasureVoice()
    {
        if (_voice.MicMuted) return VoidLast.Monster.VoiceNoise.Level.None;
        string me = _voice.MyPlayerId;
        if (string.IsNullOrEmpty(me)) return VoidLast.Monster.VoiceNoise.Level.None;
        bool speaking = _voice.IsSpeaking(_voice.NearChannel, me) || (_transmitting && _voice.IsSpeaking(_voice.RadioChannel, me));
        if (!speaking) return VoidLast.Monster.VoiceNoise.Level.None;
        float energy = Mathf.Max(_voice.SelfEnergy(_voice.NearChannel), _transmitting ? _voice.SelfEnergy(_voice.RadioChannel) : 0f);
        var level = VoidLast.Monster.VoiceNoise.Classify(energy * GameSettings.MicSensitivity);
        return level == VoidLast.Monster.VoiceNoise.Level.None ? VoidLast.Monster.VoiceNoise.Level.Quiet : level;   // 말하는 중이면 최소 '작게'
    }

    // ------------------------------------------------------------------ radio
    void UpdateRadioChannel(bool hasRadio)
    {
        if (hasRadio != _wantRadio) { _wantRadio = hasRadio; _radioToggleAt = Time.unscaledTime + (hasRadio ? 0f : 0.6f); }
        if (Time.unscaledTime < _radioToggleAt || _wantRadio == _radioJoined) return;
        _radioJoined = _wantRadio;
        if (_radioJoined) _ = _voice.JoinGroupAsync(_voice.RadioChannel);
        else
        {
            if (_transmitting) SetTransmitting(false);
            _ = _voice.LeaveAsync(_voice.RadioChannel);
        }
    }

    void SetTransmitting(bool on)
    {
        _transmitting = on;
        // 무전 중에는 근거리 + 무전 채널 모두로 말한다.
        // 근거리 채널 육성은 듣는 쪽에서 바로 옆(radioVoiceNearDistance) 대원만 들리도록 거른다 (UpdateRadioVoiceMutes).
        // 시작 직후에는 듣는 쪽이 아직 '무전 중'을 모를 수 있으므로 잠깐 무전 채널로만 말한다.
        if (on)
        {
            _voice.SetTransmission(TransmissionMode.Single, _voice.RadioChannel);
            _nearPending = true;
            _nearOnAt = Time.unscaledTime + NearVoiceDelay();
        }
        else
        {
            _nearPending = false;
            _voice.SetTransmission(TransmissionMode.Single, _voice.NearChannel);
        }
        if (_player != null) _player.SetRadioTalking(on);
        if (_radioView != null) _radioView.Talking = on;
        PlayClip(on ? _clickOn : _clickOff);
    }

    /// <summary>
    /// 듣는 쪽 처리: 무전으로 말하고 있는 대원이 바로 옆(radioVoiceNearDistance)보다 멀리 있으면
    /// 근거리 채널의 그 사람 목소리를 내 쪽에서 끈다 → 무전기가 없으면 무전 내용이 들리지 않는다 (무전기가 있으면 무전 채널로 들림).
    /// </summary>
    float _nextMuteRefresh;

    void UpdateRadioVoiceMutes(Vector3 me)
    {
        // 1초마다 꺼 둔 목소리를 다시 끈다: 상대가 채널에 다시 들어오면(다시 참가 등) Vivox 참가자가 새로 생겨 꺼 둔 게 풀린다
        bool refresh = Time.unscaledTime >= _nextMuteRefresh;
        if (refresh) _nextMuteRefresh = Time.unscaledTime + 1f;
        foreach (var p in FpsNetworkPlayer.All)
        {
            if (p == null || p == _player) continue;
            string id = p.AuthPlayerId;
            if (string.IsNullOrEmpty(id)) continue;
            Vector3 head = HeadOf(p);
            bool mute = p.IsRadioTalking && Vector3.Distance(me, head) > radioVoiceNearDistance;
            if (mute && refresh && _nearMuted.Contains(id)) { _voice.SetLocalMute(_voice.NearChannel, id, true); continue; }
            if (mute == _nearMuted.Contains(id)) continue;
            if (!_voice.SetLocalMute(_voice.NearChannel, id, mute) && mute) continue;   // 아직 채널에 없으면 다음에 다시 시도
            if (mute) _nearMuted.Add(id); else _nearMuted.Remove(id);
        }
    }

    Vector3 MyHead()
    {
        var cam = _player.ViewCamera;
        return cam != null ? cam.transform.position : _player.transform.position + Vector3.up * 1.6f;
    }

    static Vector3 HeadOf(FpsNetworkPlayer p) => p.cameraPivot != null ? p.cameraPivot.position : p.transform.position + Vector3.up * 1.6f;

    /// <summary>죽은 뒤 근거리 음성을 듣는 자리: 관전 중인 대원의 머리 (관전 카메라 방향으로 들음)</summary>
    Vector3 ListenPosition(out Quaternion facing)
    {
        var target = SpectatorSystem.IsSpectating ? SpectatorSystem.Target : null;
        if (target != null)
        {
            var view = Camera.main;
            facing = view != null ? view.transform.rotation : target.transform.rotation;
            return HeadOf(target);
        }
        facing = _player.transform.rotation;
        return MyHead();
    }

    /// <summary>
    /// '무전 중' 신호가 다른 대원에게 도착하기까지 걸리는 시간(초).
    /// 내 신호는 방장을 거쳐 다른 대원에게 가므로 왕복 시간(RTT) 정도 + 여유. (0.2~0.6초)
    /// </summary>
    static float NearVoiceDelay()
    {
        float rttMs = 0f;
        try
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            var transport = nm != null ? nm.NetworkConfig.NetworkTransport : null;
            if (transport != null)
            {
                if (nm.IsServer)
                {
                    foreach (var id in nm.ConnectedClientsIds)
                        if (id != Unity.Netcode.NetworkManager.ServerClientId) rttMs = Mathf.Max(rttMs, transport.GetCurrentRtt(id));
                }
                else rttMs = transport.GetCurrentRtt(Unity.Netcode.NetworkManager.ServerClientId) * 2f;   // 나→방장→다른 대원
            }
        }
        catch (System.Exception) { }
        return Mathf.Clamp(0.12f + rttMs / 1000f, 0.2f, 0.6f);
    }

    // ------------------------------------------------------------------ input helpers
    // 키는 설정 창(Key 탭)에서 바꿀 수 있다: 무전 = GameAction.Radio(기본 V), 마이크 = GameAction.MicMute(기본 M)
    const int KeyV = 0, KeyM = 1;
    static bool KeyHeld(int key) => GameKeys.Held(key == KeyV ? GameAction.Radio : GameAction.MicMute);
    static bool KeyDown(int key) => GameKeys.Down(key == KeyV ? GameAction.Radio : GameAction.MicMute);
    static bool CursorLocked() => Cursor.lockState == CursorLockMode.Locked && Application.isFocused;

    // ------------------------------------------------------------------ sounds
    void BuildSounds()
    {
        _sfx = gameObject.AddComponent<AudioSource>();
        _sfx.playOnAwake = false; _sfx.spatialBlend = 0; _sfx.volume = radioClickVolume;
        GameAudio.Route(_sfx);
        _clickOn = Tone("RadioOn", new[] { 1250f, 1650f }, 0.07f);
        _clickOff = Tone("RadioOff", new[] { 1650f, 1100f }, 0.08f);
    }

    void PlayClip(AudioClip clip) { if (_sfx != null && clip != null) _sfx.PlayOneShot(clip, radioClickVolume); }

    static AudioClip Tone(string name, float[] freqs, float seconds)
    {
        int rate = 44100, n = (int)(rate * seconds * freqs.Length);
        var data = new float[n];
        int per = n / freqs.Length;
        for (int i = 0; i < n; i++)
        {
            float f = freqs[Mathf.Min(freqs.Length - 1, i / per)];
            float t = (float)i / rate, local = (float)(i % per) / per;
            float env = Mathf.Clamp01(local * 20f) * Mathf.Clamp01((1 - local) * 12f);
            data[i] = Mathf.Sin(2 * Mathf.PI * f * t) * 0.5f * env;
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ------------------------------------------------------------------ HUD
    void BuildHud()
    {
        // "시안 C · 최소 표시": 오른쪽 위에 상자 없이 상태 글자 + 작은 마이크 막대 + 마이크 그림
        var canvas = HudStyle.Canvas(transform, "VoiceHUD", 40);
        var root = HudStyle.Group(canvas.transform, "Voice");
        HudStyle.Place(root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-HudStyle.Margin, -48), new Vector2(560, 130));

        _dot = HudStyle.Img(root, "Mic Icon", HudStyle.Ink, HudStyle.Glyph(HudGlyph.Mic));
        HudStyle.Place(_dot.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(22, 22));
        _meterSegs = new Image[5];
        for (int i = 0; i < _meterSegs.Length; i++)
        {
            _meterSegs[i] = HudStyle.Img(root, "Seg" + i, HudStyle.Faint);
            float h = new[] { 5f, 10f, 15f, 11f, 7f }[i];
            HudStyle.Place(_meterSegs[i].rectTransform, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-34 - (4 - i) * 5f, -11), new Vector2(2, h));
        }
        _mode = NewText(root, "Mode", "", 15, HudStyle.Soft, TextAlignmentOptions.Right);
        HudStyle.Place(_mode.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-66, 0), new Vector2(400, 22));
        _mic = NewText(root, "Mic", "", 13, HudStyle.Danger, TextAlignmentOptions.Right);
        HudStyle.Place(_mic.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -26), new Vector2(300, 18));
        _sub = NewText(root, "Sub", "", 13, HudStyle.Dim, TextAlignmentOptions.TopRight);
        _sub.textWrappingMode = TextWrappingModes.Normal;
        HudStyle.Place(_sub.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -26), new Vector2(420, 40));
        _speakingText = NewText(root, "Speaking", "", 14, HudStyle.Soft, TextAlignmentOptions.TopRight);
        HudStyle.Place(_speakingText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -68), new Vector2(520, 22));
        _hint = NewText(root, "Hint", "", 13, HudStyle.Dim, TextAlignmentOptions.Right);
        HudStyle.Place(_hint.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -92), new Vector2(520, 20));
    }

    Image NewImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color; img.raycastTarget = false;
        return img;
    }

    TMP_Text NewText(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        HudStyle.ApplyText(t, font);
        t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
        return t;
    }

    static void Place(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
    }

    void SetHud(string mode, string sub, Color color)
    {
        if (_mode == null) return;
        // 평소(근거리 대화)엔 설명을 숨기고, 연결 중·오류·무전·사망 때만 한 줄 설명을 보여 준다
        bool danger = color.r > 0.9f && color.g < 0.4f, waiting = color.r > 0.9f && color.g > 0.8f && color.b < 0.4f;
        var c = danger ? HudStyle.Danger : waiting ? HudStyle.Warn : HudStyle.Ink;
        _mode.text = mode; _mode.color = danger || waiting ? c : HudStyle.Soft;
        _sub.text = mode == "근거리 대화" ? "" : sub;
        _dot.color = c;
    }

    void UpdateHud()
    {
        if (_mode == null) return;
        // 마이크 미터는 매 프레임
        float target = _voice.MicMuted ? 0 : _voice.SelfEnergy(_dead ? _voice.DeadChannel : _voice.NearChannel);
        _meter = Mathf.Lerp(_meter, target, 1 - Mathf.Exp(-(target > _meter ? 30f : 8f) * Time.unscaledDeltaTime));
        int lit = Mathf.RoundToInt(_meter * _meterSegs.Length);
        for (int i = 0; i < _meterSegs.Length; i++)
        {
            bool on = i < lit;
            _meterSegs[i].color = on ? HudStyle.Ink : HudStyle.Faint;
        }

        if (Time.unscaledTime < _nextHud) return;
        _nextHud = Time.unscaledTime + 0.15f;

        // 마이크 막대 옆: 지금 내 목소리가 몬스터에게 몇 m까지 들리는지
        if (_voice.MicMuted) _mic.text = "마이크 꺼짐";
        else if (!_dead && Time.unscaledTime < _voiceShownUntil && _voiceLevel != VoidLast.Monster.VoiceNoise.Level.None)
        {
            bool hidden = _player != null && _player.IsHiding;
            float r = VoidLast.Monster.VoiceNoise.RadiusOf(_voiceLevel, hidden);
            _mic.text = "<color=#FCD34D>목소리 " + r.ToString("0") + "m</color>" + (hidden ? " <size=80%>(캐비닛)</size>" : "");
        }
        else _mic.text = "";
        _sub.rectTransform.anchoredPosition = new Vector2(0, _voice.MicMuted ? -46 : -26);
        var inv = _player != null ? _player.Inventory : null;
        var unique = _player != null ? _player.UniqueItem : null;
        bool hasRadio = inv != null;   // 모든 대원 기본 기능

        if (_dead)
        {
            if (!_voice.IsInChannel(_voice.DeadChannel)) SetHud("사망자 대화 연결 중...", "죽은 대원끼리만 대화할 수 있습니다", new Color(0.99f, 0.88f, 0.28f));
            else SetHud("사망자 대화", "내 목소리는 죽은 대원끼리만 들립니다 · 관전 중인 대원의 목소리가 들립니다", new Color(0.75f, 0.68f, 1f));
            var dead = new List<string>();
            _voice.GetSpeakers(_voice.DeadChannel, _speakers);
            foreach (var id in _speakers) dead.Add(NameOf(id));
            _voice.GetSpeakers(_voice.NearChannel, _speakers);   // 관전 대상 근처에서 말하는 살아있는 대원
            foreach (var id in _speakers) if (!_nearMuted.Contains(id)) dead.Add(NameOf(id) + " <color=#6EE7B7>(관전)</color>");
            _speakingText.text = dead.Count > 0 ? "말하는 중: " + string.Join(", ", dead) : "";
            _hint.text = "[" + GameKeys.Label(GameAction.MicMute) + "] 마이크 " + (_voice.MicMuted ? "켜기" : "끄기");
            return;
        }
        if (_voice.State == VoiceChatService.Status.Error && !_voice.IsInChannel(_voice.NearChannel))
            SetHud("음성 다시 연결 중...", string.IsNullOrEmpty(_voice.LastError) ? "연결이 끊겨 잠시 뒤 자동으로 다시 들어갑니다" : "연결 실패: " + _voice.LastError, new Color(0.94f, 0.27f, 0.27f));
        else if (!_voice.IsInChannel(_voice.NearChannel))
            SetHud("음성 연결 중...", "Vivox 채널에 들어가는 중", new Color(0.99f, 0.88f, 0.28f));
        else if (_transmitting)
            SetHud("무전 송신 중", "무전기를 가진 대원 + 바로 옆(" + radioVoiceNearDistance.ToString("0.#") + "m) 대원에게 들립니다", new Color(0.99f, 0.65f, 0.65f));
        else if (hasRadio)
            SetHud("근거리 대화", _voice.IsInChannel(_voice.RadioChannel) ? "무전기 보유 · V를 누르는 동안 무전 (무전기를 가진 대원 + 바로 옆 대원에게 들림)" : "무전 채널에 연결하는 중...", new Color(0.43f, 0.91f, 0.72f));
        else
            SetHud("근거리 대화", "가까이 있는 대원에게만 들립니다 · 무전기를 받으면 멀리서도 대화", new Color(0.43f, 0.91f, 0.72f));

        // 말하는 사람 표시
        var parts = new List<string>();
        _voice.GetSpeakers(_voice.NearChannel, _speakers);
        foreach (var id in _speakers) parts.Add(NameOf(id));
        if (hasRadio)
        {
            _voice.GetSpeakers(_voice.RadioChannel, _speakers);
            foreach (var id in _speakers) parts.Add(NameOf(id) + " <color=#FCA5A5>(무전)</color>");
        }
        _speakingText.text = parts.Count > 0 ? "말하는 중: " + string.Join(", ", parts) : "";
        string mic = "[" + GameKeys.Label(GameAction.MicMute) + "] 마이크 " + (_voice.MicMuted ? "켜기" : "끄기");
        _hint.text = hasRadio ? "[" + GameKeys.Label(GameAction.Radio) + "] 무전   " + mic : mic;
    }

    static string NameOf(string playerId)
    {
        foreach (var p in FpsNetworkPlayer.All)
            if (p != null && p.AuthPlayerId == playerId) return string.IsNullOrEmpty(p.Nickname) ? "대원" : p.Nickname;
        return "대원";
    }
}
