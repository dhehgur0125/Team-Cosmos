using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using VoidLast.Monster;
using VoidLast.Player;

/// <summary>
/// 3층(중앙 통제 구역) 임무 진행과 클리어 판정 — 9단계 "관제와 현장". 앞 단계를 해야 다음 단계가 열린다.
///
/// 클리어 조건
///  1. 서버 관리실(SW)에서 꺼진 서버 3대를 첫 서버부터 40초 안에 모두 다시 켠다. 시간이 지나면 켜 둔 서버가 소리 없이 다시 꺼진다.
///     켤 때마다 소음(20m)이 청각형 몬스터를 부른다. 모두 켜면 보안실 문이 열리고 보안실 감시 화면(지도)이 켜진다.
///     한 명이 보안실에서 지도를 보며 무전으로 지시하고, 나머지가 현장에서 처리하는 것이 이 층의 중심이다 ("관제와 현장").
///  2. 함교 문 두 곳(E·N)의 레버를 동시에 6초 당긴다 (대원이 둘로 나뉨). 살아 있는 대원이 한 명이면 한쪽 레버를 1.5초 당겨 고정할 수 있다.
///  3. 함교 안에서 함선 상태를 확인한다.
///  4. 데이터 보관실(S)에서 항로 데이터 전송을 시작한다 (약 2분, 방을 지킬 필요 없음).
///     전송 중 차단기 6개 중 하나가 3번 내려간다. 내려간 차단기는 보안실 감시 화면 지도에만 보이고, 제한 시간 안에 F 2초로 올리지 못하면 진행률 −20%.
///     제한 시간은 살아 있는 대원 수에 따라 다르다 (GameBalance.breakerSecondsByCrew).
///     혼자 살아남았으면 지도를 봐 줄 사람이 없으므로 화면·스캔에 차단기 위치가 바로 나온다 (2026-12-24).
///  5. 중앙 관제실 콘솔에서 최종 전송: 30초 경보 동안 몬스터가 몰려온다. 그동안 계단 문은 잠겨 있다 (안전한 계단실에서 기다리지 못하게, 2026-12-25).
///  6. 경보가 끝나면 A·B 계단 문이 모두 열리고 모든 몬스터가 쫓아온다. 첫 대원이 들어간 계단으로 정해지고(exitSide),
///     살아 있는 대원이 모두 그 계단실에 들어가거나,
///     첫 대원이 들어가고 30초(GameBalance.floor3EscapeSeconds)가 지나면 문이 쾅 닫히고 2층으로 내려간다 (FloorTransition).
///     그때 밖에 남은 대원은 쓰러진 채로 2층에 도착한다 (고치에서 구출, 2026-12-25).
///  살아 있는 대원이 한 명도 없으면 임무 실패.
///
/// 멀티플레이: 판정은 방장(서버)만 하고 상태는 모든 대원에게 동기화된다 (게임 도중 들어온 대원도 같은 상태를 받는다).
/// 오프라인(씬을 바로 실행): 같은 규칙을 이 컴퓨터에서 그대로 진행한다.
/// 장치·문·차단기 배치는 메뉴 Tools/VOID LAST/Multiplayer/6c Build F3 Mission (F3MissionSetup).
/// </summary>
[DisallowMultipleComponent]
public sealed class F3MissionDirector : NetworkBehaviour, IFloorMission, IFloorMissionGoals
{
    public enum Phase : byte { Objectives = 0, Exit = 1, Failed = 2 }

    public struct MissionState : INetworkSerializable, IEquatable<MissionState>
    {
        public byte phase;
        public byte servers;            // 다시 켠 서버 (비트: 1번 = 1, 2번 = 2, 3번 = 4 …)
        public byte serverClock;        // 서버 제한 시간 남은 초 (0 = 안 돌아감)
        public byte levers;             // 비트 0·1 = 지금 당기는 중, 비트 2·3 = 고정됨 (혼자일 때)
        public byte leverProgress;      // 두 레버를 함께 당긴 시간 (0.5초 단위)
        public bool bridgeOpen;         // 레버로 함교 문을 열었는지
        public bool statusChecked;      // 함교에서 함선 상태를 확인했는지
        public byte download;           // 0 대기, 1 전송 중, 2 완료
        public float downloadProgress;  // 0~1
        public bool downloadPaused;     // 차단기가 내려가 멈춤
        public byte breaker;            // 내려간 차단기 번호 + 1 (0 = 없음)
        public byte breakerClock;       // 복구 남은 초
        public byte penalties;          // 복구 못 해서 진행률이 깎인 횟수
        public byte transmit;           // 0 대기, 1 경보, 2 탈출(계단 문 열림), 3 문 닫힘(이동)
        public byte clock;              // 경보 남은 초 / 탈출: 문 닫히기까지 남은 초 (0 = 아직 아무도 안 들어감)
        public bool sent;               // 최종 전송 완료
        public byte exitSide;           // 탈출 계단: 0 아직 안 정해짐, 1 A, 2 B (첫 대원이 들어간 쪽)

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref phase);
            s.SerializeValue(ref servers);
            s.SerializeValue(ref serverClock);
            s.SerializeValue(ref levers);
            s.SerializeValue(ref leverProgress);
            s.SerializeValue(ref bridgeOpen);
            s.SerializeValue(ref statusChecked);
            s.SerializeValue(ref download);
            s.SerializeValue(ref downloadProgress);
            s.SerializeValue(ref downloadPaused);
            s.SerializeValue(ref breaker);
            s.SerializeValue(ref breakerClock);
            s.SerializeValue(ref penalties);
            s.SerializeValue(ref transmit);
            s.SerializeValue(ref clock);
            s.SerializeValue(ref sent);
            s.SerializeValue(ref exitSide);
        }

        public bool Equals(MissionState o) =>
            phase == o.phase && servers == o.servers && serverClock == o.serverClock && levers == o.levers && leverProgress == o.leverProgress &&
            bridgeOpen == o.bridgeOpen && statusChecked == o.statusChecked && download == o.download &&
            Mathf.Approximately(downloadProgress, o.downloadProgress) && downloadPaused == o.downloadPaused &&
            breaker == o.breaker && breakerClock == o.breakerClock && penalties == o.penalties && transmit == o.transmit && clock == o.clock && sent == o.sent && exitSide == o.exitSide;
    }

    /// <summary>감시 화면 지도에 그리는 방 (area = 월드 x, z 범위)</summary>
    [Serializable]
    public struct MapRoom { public string name; public Rect area; }

    [Header("장치")]
    [Tooltip("다시 켜야 하는 서버 (MissionInteractable.index = 배열 순서)")]
    public MissionInteractable[] servers;
    public MissionInteractable bridgeStatus;
    public MissionInteractable routeDownload;
    [Tooltip("보안실 감시 화면 (누르고 있는 동안 지도: 몬스터·대원·차단기)")]
    public MissionInteractable monsterMonitor;
    [Tooltip("중앙 관제실 최종 전송 콘솔. 비어 있으면 예전처럼 감시 화면이 최종 전송 콘솔을 겸한다")]
    public MissionInteractable transmitConsole;
    [Tooltip("예전 격납고 관제실 콘솔 (9단계부터 쓰지 않음, 표시등만 꺼 둠)")]
    public MissionInteractable hangarUplink;
    [Tooltip("전송 중 내려가는 차단기 (MissionInteractable.index = 배열 순서)")]
    public MissionInteractable[] breakers;

    [Header("잠긴 문 (열리면 위로 올라가 천장 속으로 들어간다)")]
    [Tooltip("서버를 모두 켜면 열리는 보안실 문")]
    public F2MissionDirector.LockdownDoor[] securityDoors;
    [Tooltip("두 레버로 여는 함교 문 (문마다 레버가 하나. index = 레버 번호)")]
    public F2MissionDirector.LockdownDoor[] bridgeDoors;
    [Min(0.2f)] public float doorSeconds = 1.6f;

    [Header("구역 (월드 좌표)")]
    [Tooltip("서버를 켜기 전에는 들어갈 수 없는 보안실. 여기에는 고치가 생기지 않는다")]
    public Bounds securityRoom = new Bounds(new Vector3(-35f, 18f, 28f), new Vector3(16f, 6f, 20f));
    [Tooltip("문을 열기 전에는 들어갈 수 없는 함교. 여기에는 고치가 생기지 않는다")]
    public Bounds bridgeRoom = new Bounds(new Vector3(-6f, 18f, 29f), new Vector3(24f, 6f, 18f));
    [Tooltip("항로 데이터 단말이 있는 데이터 보관실 (캐비닛 배치 기준)")]
    public Bounds dataRoom = new Bounds(new Vector3(-1f, 18f, -50f), new Vector3(20f, 6f, 16f));
    [Tooltip("임무를 끝내면 켜지는 계단 입구 안내등 (A·B)")]
    public Light[] exitLights;

    [Header("규칙 · 서버")]
    [Tooltip("첫 서버를 켠 뒤 나머지를 모두 켜야 하는 시간(초)")]
    [Min(5f)] public float serverWindowSeconds = 40f;
    [Tooltip("서버를 켤 때 나는 소음이 청각형 몬스터에게 들리는 반경(m)")]
    [Min(1f)] public float serverNoiseRadius = 20f;

    [Header("규칙 · 함교 레버")]
    [Tooltip("두 레버를 함께 당겨야 하는 시간(초)")]
    [Min(1f)] public float leverSeconds = 6f;
    [Tooltip("살아 있는 대원이 한 명일 때 레버 하나를 고정하는 데 걸리는 시간(초)")]
    [Min(0.3f)] public float soloLatchSeconds = 1.5f;

    [Header("규칙 · 항로 데이터 전송")]
    [Min(5f)] public float downloadSeconds = 120f;
    [Min(3f)] public float downloadNoiseInterval = 15f;
    [Tooltip("전송 소음이 청각형 몬스터에게 들리는 반경(m)")]
    [Min(5f)] public float downloadNoiseRadius = 100f;
    [Tooltip("전송 중 차단기가 내려가는 횟수 (구간마다 한 번)")]
    [Min(0)] public int breakerTrips = 3;
    [Tooltip("전송을 시작한 뒤 이 시간(초) 안에는 차단기가 내려가지 않는다 (자리를 잡을 시간)")]
    [Min(0f)] public float firstTripSeconds = 20f;
    [Tooltip("차단기를 제한 시간(GameBalance.breakerSecondsByCrew) 안에 못 올리면 깎이는 진행률")]
    [Range(0f, 1f)] public float breakerPenalty = 0.2f;
    [Tooltip("차단기가 내려갈 때 불꽃 소음 반경(m)")]
    [Min(1f)] public float sparkNoiseRadius = 20f;

    [Header("규칙 · 최종 전송과 탈출")]
    [Min(0.5f)] public float transmitHoldSeconds = 3f;
    [Min(5f)] public float alarmSeconds = 30f;
    [Tooltip("경보 소음 반경(m). 4초마다 콘솔에서 울린다")]
    [Min(5f)] public float alarmNoiseRadius = 60f;
    float escapeWaitSeconds;   // 첫 대원이 계단실에 들어간 뒤 문이 닫히기까지(초). GameBalance.floor3EscapeSeconds

    [Header("감시 화면 지도 (메뉴 6c가 맵 배치 파일에서 채운다)")]
    public MapRoom[] mapRooms;
    public Rect[] mapCorridors;

    [Header("UI / 이야기")]
    public TMP_FontAsset font;
    [TextArea(4, 12)]
    public string bridgeStatusText = DefaultStatusText;

    public const string DefaultStatusText =
        "<b>함교 · 함선 상태</b>\n\n" +
        "주 동력 — 비상 전원으로 가동 중\n" +
        "선내 생체 반응 — <color=#FCA5A5>여러 곳에서 감지</color>\n" +
        "1층 보조 우주선 격납고 — <color=#FCA5A5>잠김</color>\n\n" +
        "보조 우주선을 띄우려면 <b>항로 데이터</b>가 필요합니다.\n" +
        "· 데이터 보관실에서 항로 데이터 전송을 시작하십시오 (약 2분 · 차단기가 내려가면 다시 올리십시오)\n" +
        "· 중앙 관제실 콘솔에서 1층으로 최종 전송하면 격납고 잠금이 풀립니다";

    public static F3MissionDirector Instance { get; private set; }

    readonly NetworkVariable<MissionState> _net = new NetworkVariable<MissionState>();
    readonly List<FpsHealth> _players = new List<FpsHealth>();
    MissionState _offline, _shown;
    bool _shownInit, _statusShownOnce;
    // 판정 쪽(방장·오프라인)에서만 쓰는 정밀 값 (네트워크로는 초·0.5% 단위 값만 보냄)
    float _downloadAccum, _serverDeadline, _leverHold, _breakerDeadline, _alarmEnd, _nextPulse, _escapeEnd, _leaveAt;
    readonly float[] _leverSeen = { -99f, -99f }, _latchHold = new float[2];
    float[] _tripAt = Array.Empty<float>();
    int _trips, _lastBreaker = -1, _breakerCrew;
    bool _leaveCalled;
    int _radioShown = -1;
    // 내 화면
    float _nextNoise, _cooldown, _hold, _nextLeverPulse, _nextAlarmSound;
    string _lastVisualKey;
    MissionHud _hud;
    F3MonitorMap _map;
    Vector3[] _breakerPoints;
    AudioClip _clankClip, _sirenClip, _sparkClip;
    const float SirenSeconds = 4f;   // 경보 사이렌 한 번 길이 = 경보 소음 간격
    // 내려간 차단기 불꽃 (각 화면에서 상태를 보고 직접 만든다)
    ParticleSystem[] _sparks;
    Light[] _sparkLights;
    ParticleSystem[][] _energy;      // 차단기 소품에 원래 있는 전기 효과 (내려가면 꺼짐)
    float _nextSpark;
    // 판 기록용 (각 화면에서 상태 변화를 보고 센다)
    float _tFirstServer = -1f, _tServersDone = -1f, _tBridge = -1f, _tDownload = -1f, _tDownloadDone = -1f, _tAlarm = -1f, _tExit = -1f, _tClosed = -1f;
    int _serverFails, _breakerTrips, _breakerFixed;

    public MissionState State => IsSpawned ? _net.Value : _offline;
    /// <summary>판정을 맡는 쪽인지 (방장 또는 오프라인)</summary>
    bool Judges => !IsSpawned || IsServer;
    int ServerCount => servers != null ? servers.Length : 0;
    int AllServersMask => (1 << ServerCount) - 1;
    int BreakerCount => breakers != null ? breakers.Length : 0;
    static bool AllOn(MissionState s, int mask) => mask != 0 && (s.servers & mask) == mask;

    /// <summary>최종 전송을 하는 콘솔 (경보 소리가 나는 곳)</summary>
    MissionInteractable TransmitPoint => transmitConsole != null ? transmitConsole : monsterMonitor;
    /// <summary>이 장치가 최종 전송 콘솔인지</summary>
    bool IsTransmitDevice(MissionInteractable d) => d != null && d == TransmitPoint && (d.kind == MissionInteractable.Kind.FinalTransmit || transmitConsole == null);

    public bool ExitUnlocked => State.phase == (byte)Phase.Exit;

    /// <summary>스캐너 길 안내: 지금 쓸 수 있는 장치 (감시 지도·이미 본 상태 화면은 뺌), 없으면 다음에 갈 곳</summary>
    public void CollectGoals(FpsHealth me, List<MissionGoal> goals)
    {
        var s = State;
        if (s.phase != (byte)Phase.Objectives) return;
        bool solo = FloorMission.LivingPlayers() <= 1;
        FloorMission.AddDevices(this, goals, d =>
        {
            if (d.kind == MissionInteractable.Kind.MonsterMonitor) return IsTransmitDevice(d) && TransmitReady(s);
            if (d.kind == MissionInteractable.Kind.BridgeStatus) return s.bridgeOpen && !s.statusChecked;
            // 내려간 차단기는 보안실 감시 화면으로 찾는 일이라 스캔 안내(화살표·TAB 지도)에 넣지 않는다 (2026-12-07). 혼자 남았을 때만 넣는다
            if (d.kind == MissionInteractable.Kind.Breaker && !solo) return false;
            return Available(d, s, out _);
        });
        // 전송을 시작하기 전에 한 명이 감시 화면에 가 있어야 한다 (단말에서 165m)
        if (s.statusChecked && s.download == 0 && !solo) FloorMission.AddDevices(this, goals, d => d == monsterMonitor, "감시 화면 (한 명 먼저)");
        if (goals.Count > 0) return;
        // 전송 중에는 단말을 지킬 필요가 없다: 여럿이면 감시 화면, 혼자면 다음에 쓸 최종 전송 콘솔
        if (s.download == 1 && !solo) FloorMission.AddDevices(this, goals, d => d == monsterMonitor, "감시 화면 (차단기 찾기)");
        else if (s.download == 1) FloorMission.AddDevices(this, goals, IsTransmitDevice, "최종 전송 콘솔 (다음 할 일)");
        else if (s.transmit == 1) FloorMission.AddDevices(this, goals, IsTransmitDevice, "최종 전송 · 버티기");
    }

    public bool IsInLockedArea(Vector3 point)
    {
        var s = State;
        return (!AllOn(s, AllServersMask) && securityRoom.Contains(point)) || (!s.bridgeOpen && bridgeRoom.Contains(point));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    void Awake()
    {
        Instance = this;
        // 밸런스 설정: 전송 시간 × 인원 배율, 소음 반경, 탈출 시간 (GameBalance)
        downloadSeconds *= GameBalance.HoldoutScale;
        downloadNoiseRadius = GameBalance.Current.holdoutNoiseRadius;
        escapeWaitSeconds = GameBalance.Current.floor3EscapeSeconds;
        FloorMission.Register(this);
        RememberClosed(securityDoors);
        RememberClosed(bridgeDoors);
        _clankClip = F2MissionDirector.MakeClank();
        _sirenClip = MakeSiren();
        _sparkClip = MakeSpark();
        AdaptiveChaseDirector.EscapeRush = false;
        _breakerPoints = new Vector3[BreakerCount];
        for (int i = 0; i < BreakerCount; i++) _breakerPoints[i] = breakers[i] != null ? breakers[i].transform.position : Vector3.zero;
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        AdaptiveChaseDirector.EscapeRush = false;
        FloorMission.Unregister(this);
        base.OnDestroy();
    }

    void Start()
    {
        _hud = new MissionHud(transform, font, "3층 · 중앙 통제 구역");
        _map = new F3MonitorMap(_hud, mapRooms, mapCorridors, FloorTransition.Instance != null ? FloorTransition.Instance.FloorY : 16f);
        ApplyVisuals(State, true);
    }

    void SetState(MissionState s)
    {
        if (IsSpawned) { if (IsServer && !_net.Value.Equals(s)) _net.Value = s; }
        else _offline = s;
    }

    void Update()
    {
        if (Judges) Simulate(Time.deltaTime);
        var s = State;
        ApplyEscape(s);
        ApplyVisuals(s, false);
        BreakerEffects(s);
        AnimateDoors(securityDoors, AllOn(s, AllServersMask));
        AnimateDoors(bridgeDoors, s.bridgeOpen);
        AnnounceChanges(s);
        LocalInteraction(s);
        UpdateHud(s);
    }

    // ================================================================== 방장(또는 오프라인) 판정
    void CollectPlayers()
    {
        _players.Clear();
        if (IsSpawned)
        {
            foreach (var p in FpsNetworkPlayer.All) if (p != null && p.Health != null) _players.Add(p.Health);
        }
        else
        {
            foreach (var h in FindObjectsByType<FpsHealth>(FindObjectsSortMode.None)) if (h.isActiveAndEnabled) _players.Add(h);
        }
    }

    static bool Alive(FpsHealth h) => h != null && h.isActiveAndEnabled && !h.IsDead;
    static byte Seconds(float left) => (byte)Mathf.Clamp(Mathf.CeilToInt(left), 0, 255);

    void Simulate(float dt)
    {
        var s = State;
        if (s.phase == (byte)Phase.Failed) return;
        CollectPlayers();
        int alive = 0;
        foreach (var p in _players) if (Alive(p)) alive++;

        // 실패: 대원이 있었는데 모두 사망
        if (_players.Count > 0 && alive == 0) { s.phase = (byte)Phase.Failed; SetState(s); return; }

        if (s.phase == (byte)Phase.Objectives)
        {
            ServerWindow(ref s);
            if (AllOn(s, AllServersMask) && !s.bridgeOpen) Levers(ref s, alive, dt);
            else { s.levers = 0; s.leverProgress = 0; }
            if (s.download == 1) Download(ref s, alive, dt);
            if (s.transmit == 1) Alarm(ref s);
        }
        if (s.phase == (byte)Phase.Exit) Escape(ref s);
        SetState(s);
    }

    /// <summary>첫 서버부터 제한 시간 안에 모두 켜야 한다. 넘기면 켜 둔 서버가 소리 없이 다시 꺼진다</summary>
    void ServerWindow(ref MissionState s)
    {
        if (s.servers == 0 || AllOn(s, AllServersMask)) { s.serverClock = 0; _serverDeadline = 0f; return; }
        if (_serverDeadline <= 0f) _serverDeadline = Time.time + serverWindowSeconds;   // 방장이 바뀌는 등으로 시작 시각을 모를 때
        float left = _serverDeadline - Time.time;
        if (left <= 0f) { s.servers = 0; s.serverClock = 0; _serverDeadline = 0f; }
        else s.serverClock = Seconds(left);
    }

    /// <summary>두 레버를 함께 당긴 시간을 잰다 (한쪽이라도 놓으면 처음부터). 혼자면 한쪽을 고정할 수 있다</summary>
    void Levers(ref MissionState s, int alive, float dt)
    {
        int held = 0;
        for (int i = 0; i < 2; i++) if (Time.time - _leverSeen[i] < 0.7f) held |= 1 << i;   // 신호는 0.15초마다 온다. 네트워크가 잠깐 끊겨도 처음부터 다시 하지 않게 여유를 둔다
        int latched = (s.levers >> 2) & 3;
        if (alive <= 1 && latched == 0)
            for (int i = 0; i < 2; i++)
            {
                _latchHold[i] = (held & (1 << i)) != 0 ? _latchHold[i] + dt : 0f;
                if (_latchHold[i] >= soloLatchSeconds) { latched |= 1 << i; _latchHold[0] = _latchHold[1] = 0f; break; }
            }
        _leverHold = (held | latched) == 3 ? _leverHold + dt : 0f;
        if (_leverHold >= leverSeconds) { s.bridgeOpen = true; _leverHold = 0f; held = latched = 0; }
        s.levers = (byte)(held | (latched << 2));
        s.leverProgress = (byte)Mathf.Min(255, Mathf.FloorToInt(_leverHold * 2f));
    }

    void Download(ref MissionState s, int alive, float dt)
    {
        if (_downloadAccum < s.downloadProgress) _downloadAccum = s.downloadProgress;   // 방장이 바뀌는 등으로 값이 어긋났을 때 보정
        if (s.breaker != 0)
        {
            if (alive < _breakerCrew) { _breakerDeadline += GameBalance.BreakerSeconds(alive) - GameBalance.BreakerSeconds(_breakerCrew); _breakerCrew = alive; }   // 도중에 대원이 쓰러짐
            float left = _breakerDeadline - Time.time;
            if (left <= 0f)
            {
                // 복구 실패: 진행률이 깎이고 예비 회로로 다시 이어진다 (전송이 멈춘 채로 막히지 않게)
                _downloadAccum = Mathf.Max(0f, _downloadAccum - breakerPenalty);
                s.breaker = 0; s.breakerClock = 0; s.penalties++;
            }
            else s.breakerClock = Seconds(left);
        }
        else
        {
            _downloadAccum = Mathf.Min(1f, _downloadAccum + dt / downloadSeconds);
            if (_trips < _tripAt.Length && _downloadAccum >= _tripAt[_trips]) Trip(ref s, alive);
        }
        s.downloadPaused = s.breaker != 0;
        // 화면/네트워크용 값은 0.5% 단위로 끊어서 보낸다
        s.downloadProgress = _downloadAccum >= 1f ? 1f : Mathf.Floor(_downloadAccum * 200f) / 200f;
        if (Time.time >= _nextNoise) { _nextNoise = Time.time + GameBalance.NextHoldoutNoise((1f - _downloadAccum) * downloadSeconds); MissionNoise(routeDownload, downloadNoiseRadius); }
        if (_downloadAccum >= 1f) { s.download = 2; s.downloadPaused = false; s.breaker = 0; s.breakerClock = 0; }
    }

    /// <summary>차단기 하나를 내린다 (바로 전과 다른 것). 불꽃 소음이 몬스터를 부른다</summary>
    void Trip(ref MissionState s, int alive)
    {
        _trips++;
        int count = 0;
        for (int i = 0; i < BreakerCount; i++) if (breakers[i] != null && i != _lastBreaker) count++;
        if (count == 0) return;
        int pick = UnityEngine.Random.Range(0, count);
        for (int i = 0; i < BreakerCount; i++)
        {
            if (breakers[i] == null || i == _lastBreaker) continue;
            if (pick-- > 0) continue;
            _lastBreaker = i;
            s.breaker = (byte)(i + 1);
            _breakerCrew = alive;
            float seconds = GameBalance.BreakerSeconds(alive);
            _breakerDeadline = Time.time + seconds;
            s.breakerClock = Seconds(seconds);
            MissionNoise(breakers[i], sparkNoiseRadius);
            return;
        }
    }

    /// <summary>최종 전송 경보: 콘솔에서 소음이 울리고 눈 있는 몬스터도 콘솔로 온다</summary>
    void Alarm(ref MissionState s)
    {
        float left = _alarmEnd - Time.time;
        if (_alarmEnd <= 0f) { _alarmEnd = Time.time + alarmSeconds; left = alarmSeconds; }
        var console = TransmitPoint;
        if (Time.time >= _nextPulse && console != null)
        {
            _nextPulse = Time.time + 4f;
            MissionNoise(console, alarmNoiseRadius);
            foreach (var eyed in FindObjectsByType<EyedMonsterAI>(FindObjectsSortMode.None)) eyed.Alert(console.transform.position);
        }
        if (left > 0f) { s.clock = Seconds(left); return; }
        s.transmit = 2; s.sent = true; s.phase = (byte)Phase.Exit; s.clock = 0;
        _nextPulse = 0f; _escapeEnd = 0f;
    }

    /// <summary>탈출: 몬스터가 계단 밖 대원을 쫓는다. 모두 들어가거나 첫 대원 뒤 제한 시간이 지나면 문을 닫고 내려간다</summary>
    void Escape(ref MissionState s)
    {
        if (s.transmit == 3)
        {
            if (!_leaveCalled && Time.time >= _leaveAt && FloorTransition.Instance != null) _leaveCalled = FloorTransition.Instance.BeginMove(ExitSide(s), false);
            return;
        }
        if (s.transmit != 2) return;
        int alive = 0, inside = 0;
        // 첫 대원이 들어간 계단으로 정한다. 나머지도 그 계단으로 와야 한다
        if (s.exitSide == 0)
            foreach (var p in _players)
            {
                char side = Alive(p) ? StairAt(p.transform.position) : '-';
                if (side == '-' || (FloorTransition.Instance != null && !FloorTransition.Instance.AllowsSide(side))) continue;
                s.exitSide = side == 'A' ? (byte)1 : (byte)2;
                break;
            }
        foreach (var p in _players)
        {
            if (!Alive(p)) continue;
            alive++;
            Vector3 at = p.transform.position;
            char side = StairAt(at);
            if (side != '-')
            {
                if (s.exitSide != 0 && side == ExitSide(s)) inside++;
                continue;   // 어느 계단실이든 안에 있으면 몬스터를 부르지 않는다
            }
            if (Time.time >= _nextPulse)
            {
                // 계단 밖에 남은 대원 쪽으로 몬스터를 부른다 (청각형은 소리, 눈 있는 몬스터는 위치)
                GunNoise.Emit(at, 25f);
                foreach (var eyed in FindObjectsByType<EyedMonsterAI>(FindObjectsSortMode.None)) eyed.Alert(at);
            }
        }
        if (Time.time >= _nextPulse) _nextPulse = Time.time + 3f;
        // 시간이 끝났는데 계단실이 비어 있으면(도로 나옴·접속 끊김) 계단을 다시 고른다. 잠깐 나갔다 들어오는 것으로는 시간이 늘지 않는다
        if (inside == 0 && _escapeEnd > 0f && Time.time >= _escapeEnd) { s.exitSide = 0; _escapeEnd = 0f; }
        if (inside > 0 && _escapeEnd <= 0f) _escapeEnd = Time.time + escapeWaitSeconds;
        s.clock = _escapeEnd > 0f ? Seconds(Mathf.Max(0f, _escapeEnd - Time.time)) : (byte)0;
        if (alive > 0 && (inside >= alive || (_escapeEnd > 0f && Time.time >= _escapeEnd)))
        {
            s.transmit = 3; s.clock = 0;
            // 밖에 남은 대원은 쓰러진다 (쓰러진 채로 2층에 도착해 고치에서 구출을 기다림)
            foreach (var p in _players) if (Alive(p) && StairAt(p.transform.position) != ExitSide(s)) p.TakeDamage(p.Maximum);
            _leaveAt = Time.time + 1.1f;   // 문이 쾅 닫히는 걸 보고 나서 어두워진다
        }
    }

    /// <summary>정해진 탈출 계단 (아직이면 B)</summary>
    static char ExitSide(MissionState s) => s.exitSide == 1 ? 'A' : 'B';
    /// <summary>이 위치가 어느 계단실 안인지 (밖이면 '-')</summary>
    static char StairAt(Vector3 at) => !StairSafeZone.Contains(at) ? '-' : at.x < 0f ? 'A' : 'B';

    /// <summary>살아 있는 대원이 계단실 안이나 문이 저절로 열리는 거리에 있는지. 있으면 최종 전송을 못 한다 (안전한 계단실에서 경보를 넘기지 못하게)</summary>
    bool CrewAtStairs()
    {
        CollectPlayers();
        foreach (var p in _players)
        {
            if (!Alive(p)) continue;
            Vector3 at = p.transform.position;
            if (StairAt(at) != '-' || new Vector2(Mathf.Abs(at.x) - StairSafeZone.DoorU, at.z).magnitude < 3f) return true;
        }
        return false;
    }

    /// <summary>상태에 맞춰 계단 문 열기·닫기 (경보 중에는 A·B 모두 잠금, 끝나면 계단이 정해지기 전까지 모두 열어 둠), 추격 제한 풀기 (모든 화면. 문은 방장 값만 쓰인다)</summary>
    void ApplyEscape(MissionState s)
    {
        bool rush = s.phase == (byte)Phase.Exit && s.transmit == 2;
        AdaptiveChaseDirector.EscapeRush = rush;
        if (s.transmit >= 2) FloorCarryOver.ChasedArrival = true;
        var doors = StairDoorController.Instance;
        if (!Judges || doors == null) return;
        int a = DoorBit(doors, 'A'), b = DoorBit(doors, 'B');
        int chosen = s.exitSide == 0 ? a | b : s.exitSide == 1 ? a : b;
        doors.forceOpenMask = rush ? chosen : 0;
        doors.forceClosedMask = s.transmit == 1 || s.transmit == 3 ? chosen : 0;
    }

    static int DoorBit(StairDoorController doors, char side)
    {
        int door = doors.FindDoor(side);
        bool allowed = FloorTransition.Instance == null || FloorTransition.Instance.AllowsSide(side);
        return door >= 0 && allowed ? 1 << door : 0;
    }

    /// <summary>현재 청각형 몬스터에게 임무 소음을 전달한다.</summary>
    void MissionNoise(MissionInteractable source, float radius)
    {
        if (source == null) return;
        GunNoise.Emit(source.transform.position, radius);
    }

    // ================================================================== 상호작용 요청
    void Request(MissionInteractable device, FpsHealth who)
    {
        if (Judges) TryApply(device.kind, device.index, who != null ? who.transform.position : Vector3.zero, who != null);
        else InteractRpc((byte)device.kind, (byte)device.index);
    }

    [Rpc(SendTo.Server)]
    void InteractRpc(byte kind, byte index, RpcParams rpcParams = default)
    {
        var player = FpsNetworkPlayer.FindByClient(rpcParams.Receive.SenderClientId);
        if (player == null || player.Health == null || player.Health.IsDead) return;
        TryApply((MissionInteractable.Kind)kind, index, player.transform.position, true);
    }

    /// <summary>레버를 당기고 있음 (누르고 있는 동안 0.15초마다)</summary>
    void PullLever(int index, FpsHealth who)
    {
        if (Judges) { if (Near(MissionInteractable.Kind.BridgeDoor, index, who != null ? who.transform.position : Vector3.zero, who != null)) _leverSeen[index & 1] = Time.time; }
        else LeverRpc((byte)index);
    }

    [Rpc(SendTo.Server)]
    void LeverRpc(byte index, RpcParams rpcParams = default)
    {
        var player = FpsNetworkPlayer.FindByClient(rpcParams.Receive.SenderClientId);
        if (player == null || player.Health == null || player.Health.IsDead) return;
        if (Near(MissionInteractable.Kind.BridgeDoor, index, player.transform.position, true)) _leverSeen[index & 1] = Time.time;
    }

    bool Near(MissionInteractable.Kind kind, int index, Vector3 from, bool checkDistance)
    {
        if (!DevicePoint(kind, index, from, out var point, out float reach)) return false;
        return !checkDistance || Vector3.Distance(from, point) <= reach + 2.5f;
    }

    /// <summary>그 장치에서 대원과 가장 가까운 지점 (거리 확인용). 없는 장치면 false</summary>
    bool DevicePoint(MissionInteractable.Kind kind, int index, Vector3 from, out Vector3 point, out float reach)
    {
        point = default; reach = 3f;
        if (kind == MissionInteractable.Kind.BridgeDoor)
        {
            if (bridgeDoors == null || index < 0 || index >= bridgeDoors.Length || bridgeDoors[index] == null || bridgeDoors[index].leaf == null) return false;
            var door = bridgeDoors[index];
            point = door.interactTrigger != null && door.interactTrigger.enabled ? door.interactTrigger.ClosestPoint(from) : door.leaf.position;
            return true;
        }
        MissionInteractable device = null;
        switch (kind)
        {
            case MissionInteractable.Kind.ServerRack: device = servers != null && index >= 0 && index < servers.Length ? servers[index] : null; break;
            case MissionInteractable.Kind.Breaker: device = index >= 0 && index < BreakerCount ? breakers[index] : null; break;
            case MissionInteractable.Kind.BridgeStatus: device = bridgeStatus; break;
            case MissionInteractable.Kind.RouteDownload: device = routeDownload; break;
            case MissionInteractable.Kind.MonsterMonitor: device = monsterMonitor; break;
            case MissionInteractable.Kind.FinalTransmit: device = transmitConsole; break;
        }
        if (device == null) return false;
        var box = device.GetComponent<Collider>();
        point = box != null ? box.ClosestPoint(from) : device.transform.position;
        reach = device.maxDistance;
        return true;
    }

    void TryApply(MissionInteractable.Kind kind, int index, Vector3 from, bool checkDistance)
    {
        if (!Near(kind, index, from, checkDistance)) return;
        var s = State;
        if (s.phase != (byte)Phase.Objectives) return;
        bool allOn = AllOn(s, AllServersMask);
        switch (kind)
        {
            case MissionInteractable.Kind.ServerRack:
                int bit = 1 << index;
                if ((s.servers & bit) != 0) return;
                if (s.servers == 0) _serverDeadline = Time.time + serverWindowSeconds;   // 첫 서버부터 시간이 흐른다
                s.servers |= (byte)bit;
                MissionNoise(servers[index], serverNoiseRadius);   // 서버 팬 소리 → 청각형 몬스터
                break;
            case MissionInteractable.Kind.BridgeStatus:
                if (!s.bridgeOpen || s.statusChecked) return;
                s.statusChecked = true;
                break;
            case MissionInteractable.Kind.RouteDownload:
                if (!allOn || !s.statusChecked || s.download != 0) return;
                s.download = 1; s.downloadProgress = 0f; s.downloadPaused = false; _downloadAccum = 0f;
                // 차단기는 구간마다 한 번씩 (전송 시작 직후·끝나기 직전은 피함)
                int trips = BreakerCount > 0 ? breakerTrips : 0;
                _tripAt = new float[trips]; _trips = 0; _lastBreaker = -1;
                for (int k = 0; k < trips; k++) _tripAt[k] = Mathf.Max(firstTripSeconds / downloadSeconds, UnityEngine.Random.Range((k + 0.15f) / trips, (k + 0.85f) / trips));
                _nextNoise = Time.time + GameBalance.NextHoldoutNoise(downloadSeconds);
                MissionNoise(routeDownload, downloadNoiseRadius);
                break;
            case MissionInteractable.Kind.Breaker:
                if (s.download != 1 || s.breaker != index + 1) return;
                s.breaker = 0; s.breakerClock = 0; s.downloadPaused = false;
                break;
            case MissionInteractable.Kind.MonsterMonitor:
            case MissionInteractable.Kind.FinalTransmit:
                // 최종 전송 콘솔이 따로 있으면 감시 화면은 지도만 보여 준다
                if (kind == MissionInteractable.Kind.MonsterMonitor && transmitConsole != null) return;
                if (s.download != 2 || s.transmit != 0 || CrewAtStairs()) return;
                s.transmit = 1; _alarmEnd = Time.time + alarmSeconds; _nextPulse = 0f;
                s.clock = Seconds(alarmSeconds);
                break;
            default:
                return;
        }
        SetState(s);
    }

    // ================================================================== 내 화면: F 길게 누르기
    static FpsHealth LocalPlayer()
    {
        if (Stage2NetworkBootstrap.IsOnline) return FpsNetworkPlayer.Local != null ? FpsNetworkPlayer.Local.Health : null;
        var cam = Camera.main;
        return cam != null ? cam.GetComponentInParent<FpsHealth>() : null;
    }

    static int LivingCrew()
    {
        if (!Stage2NetworkBootstrap.IsOnline) return 1;
        int n = 0;
        foreach (var p in FpsNetworkPlayer.All) if (p != null && p.Health != null && !p.Health.IsDead) n++;
        return n;
    }

    const string Need = "<color=#FCA5A5>";

    bool TransmitReady(MissionState s) => s.download == 2 && s.transmit == 0 && s.phase == (byte)Phase.Objectives;

    /// <summary>지금 이 장치를 쓸 수 있는지. 못 쓰면 reason에 이유(화면 안내)</summary>
    bool Available(MissionInteractable d, MissionState s, out string reason)
    {
        reason = null;
        bool allOn = AllOn(s, AllServersMask);
        bool objectives = s.phase == (byte)Phase.Objectives;
        switch (d.kind)
        {
            case MissionInteractable.Kind.ServerRack:
                if ((s.servers & (1 << d.index)) != 0) { reason = "서버 가동 중" + (s.serverClock > 0 ? "  ·  남은 시간 " + s.serverClock + "초" : ""); return false; }
                if (!objectives) { reason = ""; return false; }
                return true;
            case MissionInteractable.Kind.SecurityDoor:
                reason = allOn ? "" : Need + "잠김</color> · 서버 관리실의 서버를 모두 다시 켜야 열립니다  (" + Count(s.servers) + " / " + ServerCount + ")";
                return false;
            case MissionInteractable.Kind.BridgeDoor:
                if (s.bridgeOpen || !objectives) { reason = ""; return false; }
                if (!allOn) { reason = Need + "레버에 전력이 없습니다</color> · 서버 관리실의 서버를 먼저 모두 켜십시오"; return false; }
                return true;
            case MissionInteractable.Kind.BridgeStatus:
                return true;   // 몇 번이든 다시 볼 수 있음
            case MissionInteractable.Kind.RouteDownload:
                if (s.download == 1) { reason = "항로 데이터 전송 중  " + Mathf.RoundToInt(s.downloadProgress * 100) + "%" + (s.breaker != 0 ? "  " + Need + "차단기 내려감</color>" : ""); return false; }
                if (s.download == 2) { reason = "항로 데이터 준비 완료 · 중앙 관제실 콘솔에서 최종 전송"; return false; }
                if (!allOn) { reason = Need + "단말이 꺼져 있습니다</color> · 서버 관리실의 서버를 먼저 켜십시오"; return false; }
                if (!s.statusChecked) { reason = Need + "먼저 함교에서 함선 상태를 확인하십시오</color>"; return false; }
                if (!objectives) { reason = ""; return false; }
                return true;
            case MissionInteractable.Kind.Breaker:
                if (s.download == 1 && s.breaker == d.index + 1) return true;
                reason = s.download == 1 ? "차단기 정상" : "";
                return false;
            case MissionInteractable.Kind.MonsterMonitor:
                if (!allOn) { reason = Need + "화면이 꺼져 있습니다</color> · 서버 관리실의 서버를 먼저 켜십시오"; return false; }
                return true;   // 지도 보기 (최종 전송 콘솔이 따로 없으면 최종 전송도)
            case MissionInteractable.Kind.FinalTransmit:
                if (!allOn) { reason = Need + "콘솔이 꺼져 있습니다</color> · 서버 관리실의 서버를 먼저 켜십시오"; return false; }
                if (s.transmit == 1) { reason = Need + "최종 전송 중 · 경보 " + s.clock + "초</color> · 피하거나 숨어서 버티십시오"; return false; }
                if (s.sent || !objectives) { reason = "전송 완료 · 계단으로!"; return false; }
                if (s.download != 2) { reason = "최종 전송 콘솔 · " + Need + "항로 데이터 전송이 끝나야 쓸 수 있습니다</color>"; return false; }
                if (CrewAtStairs()) { reason = "최종 전송 콘솔 · " + Need + "계단실이나 계단 문 앞에 있는 대원이 나와야 합니다</color> (경보 동안 계단 문이 잠깁니다)"; return false; }
                return true;
        }
        reason = "";
        return false;
    }

    static int Count(int mask)
    {
        int n = 0;
        for (int m = mask; m != 0; m >>= 1) n += m & 1;
        return n;
    }

    void LocalInteraction(MissionState s)
    {
        MissionInteractable target = null;
        string prompt = "";
        float progress = 0f;
        bool showMap = false;
        var me = LocalPlayer();
        var cam = Camera.main;
        _cooldown -= Time.deltaTime;
        if (me != null && !me.IsDead && cam != null && Cursor.lockState == CursorLockMode.Locked && !FloorTransition.InCutscene)
        {
            var hits = Physics.SphereCastAll(cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)), 0.12f, 3.2f, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(me.transform)) continue;
                var d = h.collider.GetComponentInParent<MissionInteractable>();
                if (d != null) { if (h.distance <= d.maxDistance) target = d; break; }
                if (!h.collider.isTrigger) break;   // 벽 등에 가려짐
            }
        }

        bool held = GameKeys.Held(GameAction.Interact);
        string key = "[" + GameKeys.Label(GameAction.Interact) + "] ";
        if (target == null) _hold = 0f;
        else if (!Available(target, s, out var reason)) { _hold = 0f; prompt = reason ?? ""; }
        else if (target.kind == MissionInteractable.Kind.MonsterMonitor && (transmitConsole != null || !TransmitReady(s)))
        {
            // 보안실 감시 화면: 누르고 있는 동안만 지도가 뜬다 (판정 없음, 내 화면에서만)
            _hold = 0f;
            showMap = held;
            prompt = held ? "" : key + "누르고 있는 동안 " + target.actionLabel;
        }
        else if (target.kind == MissionInteractable.Kind.BridgeDoor)
        {
            // 레버: 누르고 있는 동안 계속 당긴다. 진행은 두 레버를 함께 당긴 시간 (방장 값)
            _hold = 0f;
            if (held && Time.time >= _nextLeverPulse) { _nextLeverPulse = Time.time + 0.15f; PullLever(target.index, me); }
            int on = (s.levers | (s.levers >> 2)) & 3, latched = (s.levers >> 2) & 3;
            progress = Mathf.Clamp01(s.leverProgress / (leverSeconds * 2f));
            string solo = LivingCrew() <= 1 && latched == 0 ? "   <color=#E9E6DF80>혼자면 " + soloLatchSeconds.ToString("0.#") + "초 당겨 레버를 고정</color>" : "";
            prompt = held
                ? "레버 당기는 중 · 레버 " + Count(on) + " / 2" + (Count(on) < 2 ? "  " + Need + "반대쪽 문 레버도 함께 당겨야 합니다</color>" : "  그대로 버티십시오")
                : key + "누르고 있기 · 함교 문 레버 (두 문을 동시에 " + leverSeconds.ToString("0") + "초)" + (latched != 0 ? "  · 한쪽 고정됨" : "") + solo;
        }
        else
        {
            bool transmit = IsTransmitDevice(target);
            float need = transmit ? transmitHoldSeconds : target.holdSeconds;
            if (held && _cooldown <= 0f)
            {
                _hold += Time.deltaTime;
                if (_hold >= need)
                {
                    _hold = 0f; _cooldown = 0.6f;
                    if (target.kind == MissionInteractable.Kind.BridgeStatus) ShowStatus();
                    Request(target, me);
                }
            }
            else _hold = 0f;
            progress = _hold / need;
            prompt = key + "길게 눌러 " + (transmit ? "최종 전송 · " + Need + "경보가 울립니다</color>" : target.actionLabel);
        }

        if (_hud != null) _hud.SetPrompt(prompt, progress);
        if (_map != null)
        {
            string status = s.download == 1 ? "항로 데이터 전송 " + Mathf.RoundToInt(s.downloadProgress * 100) + "%" + (s.breaker != 0 ? "  ·  <color=#FFD933>차단기 내려감 · 남은 " + s.breakerClock + "초</color>" : "")
                : s.download == 2 ? "항로 데이터 준비 완료" : "";
            _map.SetBreakers(_breakerPoints, s.download == 1 ? s.breaker - 1 : -1, status);
            _map.SetVisible(showMap);
            _map.Tick(me);
        }
    }

    void ShowStatus()
    {
        _statusShownOnce = true;
        if (_hud != null) _hud.ShowNote(bridgeStatusText, 14f);
    }

    // ================================================================== 장치 표시등 / 문 / 알림
    void ApplyVisuals(MissionState s, bool force)
    {
        string key = s.servers + "|" + s.bridgeOpen + "|" + s.statusChecked + "|" + s.download + "|" + s.breaker + "|" + s.transmit + "|" + s.phase;
        if (!force && key == _lastVisualKey) return;
        _lastVisualKey = key;
        bool allOn = AllOn(s, AllServersMask);
        if (servers != null)
            for (int i = 0; i < servers.Length; i++)
            {
                if (servers[i] == null) continue;
                if ((s.servers & (1 << i)) != 0) servers[i].SetStatus(MissionHud.Green, 1.2f); else servers[i].SetStatus(MissionHud.Red, 1.8f, 2f);
            }
        if (bridgeStatus != null)
        {
            if (s.statusChecked) bridgeStatus.SetStatus(MissionHud.Cyan, 0.5f);
            else if (s.bridgeOpen) bridgeStatus.SetStatus(MissionHud.Cyan, 1.4f, 2f);
            else bridgeStatus.SetStatus(MissionHud.Amber, 0.5f);
        }
        if (routeDownload != null)
        {
            if (s.download == 2) routeDownload.SetStatus(MissionHud.Green, 1.4f);
            else if (s.download == 1) routeDownload.SetStatus(s.downloadPaused ? MissionHud.Red : MissionHud.Amber, 2.2f, s.downloadPaused ? 6f : 3.5f);
            else if (allOn && s.statusChecked) routeDownload.SetStatus(MissionHud.Amber, 1.6f, 2f);
            else routeDownload.SetStatus(MissionHud.Amber, 0.4f);
        }
        if (breakers != null)
            for (int i = 0; i < breakers.Length; i++)
            {
                if (breakers[i] == null) continue;
                if (s.download == 1 && s.breaker == i + 1) breakers[i].SetStatus(MissionHud.Red, 2.4f, 8f);
                else if (s.download == 1) breakers[i].SetStatus(MissionHud.Green, 0.5f);
                else breakers[i].SetStatus(MissionHud.Amber, 0.15f);
            }
        var console = TransmitPoint;
        if (monsterMonitor != null && monsterMonitor != console)
        {
            // 보안실 감시 화면: 서버를 켜면 켜지고, 차단기가 내려가 있으면 노랗게 깜빡여 지도를 보라고 알린다
            if (!allOn) monsterMonitor.SetStatus(MissionHud.Red, 0.3f);
            else if (s.download == 1 && s.breaker != 0) monsterMonitor.SetStatus(MissionHud.Amber, 2.2f, 5f);
            else monsterMonitor.SetStatus(MissionHud.Cyan, 1.2f);
        }
        if (console != null)
        {
            if (!allOn) console.SetStatus(MissionHud.Red, 0.3f);
            else if (s.transmit == 1) console.SetStatus(MissionHud.Red, 2.6f, 7f);
            else if (TransmitReady(s)) console.SetStatus(MissionHud.Amber, 2f, 3f);
            else if (s.sent) console.SetStatus(MissionHud.Green, 1.2f);
            else console.SetStatus(console == monsterMonitor ? MissionHud.Cyan : MissionHud.Amber, console == monsterMonitor ? 1.2f : 0.4f);
        }
        if (hangarUplink != null) hangarUplink.SetStatus(MissionHud.Amber, 0f);
        if (exitLights != null)
            foreach (var l in exitLights)
            {
                if (l == null) continue;
                l.enabled = s.phase == (byte)Phase.Exit;
                l.color = MissionHud.Amber;
            }
    }

    static void RememberClosed(F2MissionDirector.LockdownDoor[] doors)
    {
        if (doors == null) return;
        foreach (var d in doors) if (d != null && d.leaf != null) d.closedPos = d.leaf.position;
    }

    /// <summary>잠긴 문 움직임 (상태만 보고 모든 화면에서 똑같이 움직인다)</summary>
    void AnimateDoors(F2MissionDirector.LockdownDoor[] doors, bool open)
    {
        if (doors == null) return;
        foreach (var d in doors)
        {
            if (d == null || d.leaf == null) continue;
            float target = open ? 1f : 0f;
            if (d.obstacle != null && d.obstacle.enabled == open) d.obstacle.enabled = !open;
            if (d.interactTrigger != null && d.interactTrigger.enabled == open) d.interactTrigger.enabled = !open;
            if (Mathf.Approximately(d.t, target)) continue;
            d.t = Mathf.MoveTowards(d.t, target, Time.deltaTime / doorSeconds);
            d.leaf.position = d.closedPos + d.openOffset * Mathf.SmoothStep(0, 1, d.t);
            if (d.blocker != null) d.blocker.enabled = d.t < 0.6f;
        }
    }

    // ================================================================== 차단기 불꽃 · 사이렌 · 판 기록
    /// <summary>내려간 차단기: 원래 돌던 전기 효과가 꺼지고, 불꽃이 튀며 주황 빛이 깜빡인다 (그림자 없음)</summary>
    void BreakerEffects(MissionState s)
    {
        if (BreakerCount == 0) return;
        if (_sparks == null)
        {
            _sparks = new ParticleSystem[BreakerCount];
            _sparkLights = new Light[BreakerCount];
            _energy = new ParticleSystem[BreakerCount][];
            for (int i = 0; i < BreakerCount; i++)
                if (breakers[i] != null) _energy[i] = breakers[i].GetComponentsInChildren<ParticleSystem>(true);
        }
        int tripped = s.download == 1 ? s.breaker - 1 : -1;
        for (int i = 0; i < BreakerCount; i++)
        {
            if (breakers[i] == null) continue;
            bool down = i == tripped;
            if (_energy[i] != null)
                foreach (var e in _energy[i])
                {
                    if (e == null) continue;
                    if (down && e.isPlaying) e.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    else if (!down && !e.isPlaying) e.Play(true);
                }
            if (down && _sparks[i] == null) _sparks[i] = MakeSparks(breakers[i], out _sparkLights[i]);
            if (_sparkLights[i] != null)
            {
                if (!down) _sparkLights[i].enabled = false;
                else { _sparkLights[i].enabled = true; _sparkLights[i].intensity = Mathf.MoveTowards(_sparkLights[i].intensity, 0.15f, Time.deltaTime * 12f); }
            }
        }
        if (tripped < 0 || tripped >= BreakerCount || _sparks[tripped] == null || Time.time < _nextSpark) return;
        // 불규칙하게 탁탁 튄다
        _nextSpark = Time.time + UnityEngine.Random.Range(0.35f, 1.6f);
        _sparks[tripped].Emit(UnityEngine.Random.Range(14, 30));
        if (_sparkLights[tripped] != null) _sparkLights[tripped].intensity = UnityEngine.Random.Range(2.5f, 4.5f);
        if (UnityEngine.Random.value < 0.45f) PlayAt(breakers[tripped].transform.position, _sparkClip, 0.45f);
    }

    /// <summary>차단기 위쪽 앞면에 불꽃 파티클과 깜빡이는 빛을 만든다. 재질은 차단기 소품의 전기 효과 재질을 빌린다 (빌드에 포함된 것)</summary>
    static ParticleSystem MakeSparks(MissionInteractable breaker, out Light light)
    {
        var box = breaker.GetComponent<BoxCollider>();
        var t = breaker.transform;
        Vector3 top = box != null ? t.TransformPoint(box.center + new Vector3(0f, box.size.y * 0.3f, box.size.z * 0.5f)) : t.position + Vector3.up * 1.7f;
        var go = new GameObject("Breaker Sparks");
        go.transform.SetParent(t, false);
        go.transform.position = top;
        go.transform.rotation = Quaternion.LookRotation(t.forward + Vector3.up * 0.6f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false; main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.15f));
        main.gravityModifier = 1.4f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;
        var emission = ps.emission; emission.rateOverTime = 0f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 38f; shape.radius = 0.08f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var collision = ps.collision; collision.enabled = true; collision.type = ParticleSystemCollisionType.World; collision.dampen = 0.4f; collision.bounce = 0.35f; collision.lifetimeLoss = 0.3f; collision.quality = ParticleSystemCollisionQuality.Low;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1.5f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        foreach (var other in breaker.GetComponentsInChildren<ParticleSystemRenderer>(true))
            if (other != r && other.sharedMaterial != null) { r.sharedMaterial = other.sharedMaterial; break; }

        var lightGo = new GameObject("Breaker Spark Light");
        lightGo.transform.SetParent(t, false);
        lightGo.transform.position = top + t.forward * 0.3f;
        light = lightGo.AddComponent<Light>();
        light.type = LightType.Point; light.range = 4.5f; light.intensity = 0f; light.color = new Color(1f, 0.6f, 0.2f);
        light.shadows = LightShadows.None;   // 그림자 공간을 쓰지 않게 (손전등 그림자 보호)
        light.enabled = false;
        return ps;
    }

    /// <summary>경보 사이렌: 올라갔다 내려오는 울림 (4초, 경보 소음 간격과 같음)</summary>
    internal static AudioClip MakeSiren()
    {
        const int rate = 44100;
        int n = (int)(rate * SirenSeconds);
        var data = new float[n];
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float sweep = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / 2f);   // 2초마다 한 번 오르내림
            float f = Mathf.Lerp(430f, 880f, sweep);
            phase += 2.0 * Math.PI * f / rate;
            float p = (float)phase;
            // 둥근 사각파 느낌 (홀수 배음) + 낮게 웅웅
            float v = Mathf.Sin(p) + Mathf.Sin(p * 3f) * 0.3f + Mathf.Sin(p * 5f) * 0.12f + Mathf.Sin(p * 0.5f) * 0.15f;
            float env = Mathf.Clamp01(t * 20f) * Mathf.Clamp01((SirenSeconds - t) * 20f);
            data[i] = v * 0.22f * env;
        }
        var clip = AudioClip.Create("F3 Siren", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>차단기 불꽃 소리: 짧게 지지직 탁</summary>
    static AudioClip MakeSpark()
    {
        const int rate = 44100; const float seconds = 0.5f;
        int n = (int)(rate * seconds);
        var data = new float[n];
        var rng = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float crackle = rng.NextDouble() < 0.06 ? (float)(rng.NextDouble() * 2 - 1) : 0f;
            float hiss = (float)(rng.NextDouble() * 2 - 1) * 0.25f * Mathf.Exp(-t * 9f);
            float pop = t < 0.02f ? Mathf.Sin(2f * Mathf.PI * 180f * t) * (1f - t / 0.02f) : 0f;
            data[i] = (crackle * Mathf.Exp(-t * 5f) + hiss + pop) * 0.6f;
        }
        var clip = AudioClip.Create("F3 Spark", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>판 기록 마지막 열 "임무 기록" (각 화면에서 본 진행 시각·횟수)</summary>
    void RecordProgress(MissionState prev, MissionState s)
    {
        float now = Time.time;
        bool changed = false;
        if (prev.servers == 0 && s.servers != 0 && _tFirstServer < 0f) { _tFirstServer = now; changed = true; }
        if (prev.servers != 0 && s.servers == 0) { _serverFails++; changed = true; }
        if (AllOn(s, AllServersMask) && !AllOn(prev, AllServersMask)) { _tServersDone = now; changed = true; }
        if (!prev.bridgeOpen && s.bridgeOpen) { _tBridge = now; changed = true; }
        if (prev.download == 0 && s.download == 1) { _tDownload = now; changed = true; }
        if (s.breaker != 0 && s.breaker != prev.breaker) { _breakerTrips++; changed = true; }
        if (prev.breaker != 0 && s.breaker == 0 && s.penalties == prev.penalties && s.download != 2) { _breakerFixed++; changed = true; }
        if (prev.download == 1 && s.download == 2) { _tDownloadDone = now; changed = true; }
        if (prev.transmit == 0 && s.transmit == 1) { _tAlarm = now; changed = true; }
        if (prev.transmit < 2 && s.transmit >= 2) { _tExit = now; changed = true; }
        if (prev.transmit < 3 && s.transmit == 3) { _tClosed = now; changed = true; }
        if (!changed && prev.penalties == s.penalties) return;
        string Span(float a, float b) => a >= 0f && b >= 0f ? Mathf.RoundToInt(b - a) + "초" : "-";
        PlayLog.MissionNote(
            "서버 " + Span(_tFirstServer, _tServersDone) + " 실패" + _serverFails +
            "; 레버 " + Span(_tServersDone, _tBridge) +
            "; 전송 " + Span(_tDownload, _tDownloadDone) + " 차단기 " + _breakerTrips + "회 복구" + _breakerFixed + " 실패" + s.penalties +
            "; 탈출(문 열림→닫힘) " + Span(_tExit, _tClosed) +
            "; 최종 전송까지 " + Span(_tFirstServer, _tAlarm));
    }

    void PlayAt(Vector3 position, AudioClip clip, float volume = 1f)
    {
        if (clip != null) GameAudio.PlayAt(clip, position, volume);
    }

    Vector3 StairDoorPosition(char side)
    {
        var doors = StairDoorController.Instance;
        int i = doors != null ? doors.FindDoor(side) : -1;
        return i >= 0 && doors.doors[i].root != null ? doors.doors[i].root.position : new Vector3(side == 'A' ? -42f : 42f, 16f, 0f);
    }

    void AnnounceChanges(MissionState s)
    {
        if (_hud == null) return;
        if (s.transmit == 1 && Time.time >= _nextAlarmSound && TransmitPoint != null) { _nextAlarmSound = Time.time + SirenSeconds; PlayAt(TransmitPoint.transform.position, _sirenClip); }
        if (!_shownInit) { _shownInit = true; _shown = s; if (s.statusChecked) _statusShownOnce = true; return; }
        int mask = AllServersMask;
        if (s.servers != _shown.servers)
        {
            int newly = s.servers & ~_shown.servers;
            for (int i = 0; i < ServerCount; i++)
                if ((newly & (1 << i)) != 0 && servers[i] != null) { PlayAt(servers[i].transform.position, _clankClip); GameSounds.PlayAt(GameSound.PowerOn, servers[i].transform.position); }
            if (AllOn(s, mask) && !AllOn(_shown, mask))
            {
                _hud.Toast("서버 재시작 완료 · <b>보안실</b> 문이 열리고 감시 화면이 켜졌습니다 · <b>함교 문 레버 두 개</b>를 동시에 당기십시오");
                if (securityDoors != null) foreach (var d in securityDoors) if (d != null && d.leaf != null) PlayAt(d.leaf.position, _clankClip);
            }
            else if (s.servers == 0)
                _hud.Toast("<color=#FCA5A5>시간 초과 · 켜 둔 서버가 다시 꺼졌습니다</color> · 첫 서버부터 " + serverWindowSeconds.ToString("0") + "초 안에 모두 켜십시오");
            else if (_shown.servers == 0)
                _hud.Toast("서버 재시작  " + Count(s.servers) + " / " + ServerCount + " · <color=#FCA5A5>" + serverWindowSeconds.ToString("0") + "초 안에 나머지도 켜십시오!</color> 서버 소리가 퍼집니다");
            else _hud.Toast("서버 재시작  " + Count(s.servers) + " / " + ServerCount + " · <color=#FCA5A5>서버 소리가 퍼집니다!</color>");
        }
        if ((s.levers & 12) != 0 && (_shown.levers & 12) == 0)
            _hud.Toast("레버 하나 고정 · 이제 반대쪽 문 레버를 " + leverSeconds.ToString("0") + "초 당기십시오");
        if (!_shown.bridgeOpen && s.bridgeOpen)
        {
            _hud.Toast("레버 동시 작동 · 함교 문이 열렸습니다 · 안에서 <b>함선 상태</b>를 확인하십시오");
            if (bridgeDoors != null) foreach (var d in bridgeDoors) if (d != null && d.leaf != null) PlayAt(d.leaf.position, _clankClip);
        }
        if (!_shown.statusChecked && s.statusChecked)
        {
            if (!_statusShownOnce) ShowStatus();
            _hud.Toast("함선 상태 확인 · <b>데이터 보관실</b>에서 항로 데이터 전송을 시작하십시오" + (FloorMission.LivingPlayers() <= 1 ? "" : " · 한 명은 먼저 <b>보안실 감시 화면</b>으로"));
        }
        if (_shown.download == 0 && s.download == 1)
            _hud.Toast("항로 데이터 전송 시작 · <color=#FCA5A5>소음이 퍼집니다!</color> · 차단기가 내려가면 <b>보안실 감시 화면</b>에서 찾아 무전으로 알려 주십시오");
        if (s.breaker != 0 && s.breaker != _shown.breaker)
        {
            _hud.Toast("<color=#FCA5A5>차단기가 내려갔습니다! 전송 멈춤</color> · " + (FloorMission.LivingPlayers() <= 1 ? "<b>" + BreakerPlace(s.breaker - 1) + "</b>" : "보안실 감시 화면에서 위치 확인") + " · " + s.breakerClock + "초 안에 올리십시오");
            int i = s.breaker - 1;
            if (i < BreakerCount && breakers[i] != null) { PlayAt(breakers[i].transform.position, _sparkClip, 0.9f); GameSounds.PlayAt(GameSound.PowerDown, breakers[i].transform.position); }
        }
        if (s.penalties > _shown.penalties)
            _hud.Toast("<color=#FCA5A5>차단기 복구 실패 · 예비 회로로 전환 · 진행률 −" + Mathf.RoundToInt(breakerPenalty * 100) + "%</color>");
        else if (_shown.breaker != 0 && s.breaker == 0 && s.download == 1)
            _hud.Toast("차단기 복구 · 전송 재개");
        if (_shown.download == 1 && s.download == 2)
            _hud.Toast("항로 데이터 준비 완료 · <b>중앙 관제실 콘솔</b>에서 최종 전송하십시오 · <color=#FCA5A5>경보가 울립니다</color>");
        if (_shown.transmit == 0 && s.transmit == 1)
            _hud.Banner("최종 전송 중", "경보! 몬스터가 콘솔로 몰려옵니다 · 계단 문이 열릴 때까지 " + alarmSeconds.ToString("0") + "초 버티십시오", MissionHud.Red);
        if (_shown.transmit < 2 && s.transmit == 2)
        {
            _hud.Banner("계단으로!", "전송 완료 · A·B 계단 문이 열렸습니다 · 한 곳으로 함께 뛰십시오!", MissionHud.Amber);
            PlayAt(StairDoorPosition('A'), _clankClip); PlayAt(StairDoorPosition('B'), _clankClip);
        }
        if (_shown.transmit == 2 && s.clock > 0 && _shown.clock == 0)
            _hud.Toast("<b>" + ExitSide(s) + " 계단</b>으로 모이십시오 · <color=#FCA5A5>" + escapeWaitSeconds.ToString("0") + "초 뒤 문이 닫힙니다! 밖에 남으면 쓰러집니다</color>");
        if (_shown.transmit < 3 && s.transmit == 3)
        {
            PlayAt(StairDoorPosition(ExitSide(s)), _clankClip);
            var me = LocalPlayer();
            if (me != null && StairAt(me.transform.position) != ExitSide(s)) _hud.Banner("문이 닫혔습니다", "계단 밖에 남겨졌습니다 · 2층 고치에서 동료의 구출을 기다리십시오", MissionHud.Red);
        }
        if (_shown.phase != s.phase && s.phase == (byte)Phase.Failed) _hud.Banner("임무 실패", "살아남은 대원이 없습니다", MissionHud.Red);
        RecordProgress(_shown, s);
        _shown = s;
    }

    // ================================================================== 목표 목록
    void UpdateHud(MissionState s)
    {
        if (_hud == null) return;
        bool allOn = AllOn(s, AllServersMask);
        bool solo = FloorMission.LivingPlayers() <= 1;
        // 앞 단계를 끝내야 다음 단계가 목록에 나타난다
        _hud.BeginObjectives();
        _hud.Line(allOn, "서버 관리실에서 서버 다시 켜기  <b>" + Count(s.servers) + " / " + ServerCount + "</b>" +
            (s.serverClock > 0 ? "  <color=#FCA5A5>남은 " + s.serverClock + "초</color>" : "  <color=#9FB3C2>(첫 서버부터 " + serverWindowSeconds.ToString("0") + "초)</color>"));
        if (allOn)
            _hud.Line(s.bridgeOpen, "함교 문 레버 두 개를 동시에 당기기 (동쪽·북쪽 문)" +
                (s.bridgeOpen ? "" : "  <b>" + (s.leverProgress * 0.5f).ToString("0.0") + " / " + leverSeconds.ToString("0") + "초</b>"));
        if (s.bridgeOpen) _hud.Line(s.statusChecked, "함교에서 함선 상태 확인");
        if (s.statusChecked)
        {
            if (s.download == 0) _hud.Line(false, "데이터 보관실에서 항로 데이터 전송 시작");
            else if (s.download == 1)
            {
                string note = s.breaker != 0 ? "  <color=#FCA5A5>차단기 내려감 · " + (solo ? "<b>" + BreakerPlace(s.breaker - 1) + "</b>에서" : "보안실 감시 화면에서 찾아") + " 올리기 · " + s.breakerClock + "초</color>" : "  <color=#FCA5A5>소음 주의</color>";
                _hud.Line(false, "항로 데이터 전송 중  <b>" + Mathf.RoundToInt(s.downloadProgress * 100) + "%</b>" + note);
            }
            else _hud.Line(true, "항로 데이터 전송 완료");
        }
        if (s.download == 2)
            _hud.Line(s.sent, "중앙 관제실 콘솔에서 최종 전송" + (s.transmit == 1 ? "  <color=#FCA5A5>경보 " + s.clock + "초 · 계단 문 잠김</color>" : ""));
        if (allOn && s.phase == (byte)Phase.Objectives) _hud.Raw("<color=#7FA7B8>◇</color> <color=#9FB3C2>보안실 감시 화면에서 몬스터·대원·차단기 위치 확인 가능" + (solo ? "" : " (무전으로 지시)") + "</color>");
        if (s.phase == (byte)Phase.Exit)
            _hud.Raw("<color=#FCD34D>▶</color> <b>" + (s.exitSide == 0 ? "A 또는 B 계단으로 뛰어 들어가기" : ExitSide(s) + " 계단으로 뛰어 들어가기") + "</b>" + (s.clock > 0 ? "  <color=#FCA5A5>문 닫히기까지 " + s.clock + "초 · 밖에 남으면 쓰러집니다</color>" : "  · 첫 대원이 들어간 계단으로 모두 모여야 합니다"));
        else if (s.phase == (byte)Phase.Failed) _hud.Raw("<color=#FCA5A5>■ 임무 실패</color>");
        _hud.EndObjectives();
        _radioShown = RadioStep(s);
        _hud.Radio(_radioShown, _radioShown >= 0 ? RadioLine(_radioShown) : null);
        _hud.Tick();
    }

    /// <summary>차단기가 있는 방 이름 (방 밖이면 가장 가까운 방 + "근처"). 지도와 같은 방 목록을 쓴다</summary>
    string BreakerPlace(int index)
    {
        if (_breakerPoints == null || index < 0 || index >= _breakerPoints.Length || mapRooms == null) return "차단기";
        Vector3 p = _breakerPoints[index];
        string best = null; float bestDistance = float.MaxValue;
        foreach (var r in mapRooms)
        {
            float dx = Mathf.Max(r.area.xMin - p.x, 0f, p.x - r.area.xMax), dz = Mathf.Max(r.area.yMin - p.z, 0f, p.z - r.area.yMax);
            float distance = dx * dx + dz * dz;
            if (distance < bestDistance) { bestDistance = distance; best = r.name; }
        }
        return best == null ? "차단기" : bestDistance > 1f ? best + " 근처" : best;
    }

    // ================================================================== 동료 무전 대사 (2층과 같은 방식: 지금 상태에 맞는 한 줄)
    int RadioStep(MissionState s)
    {
        if (s.phase == (byte)Phase.Failed || s.transmit == 3) return -1;
        if (s.phase == (byte)Phase.Exit) return 9;
        if (s.transmit == 1) return 8;
        if (s.download == 2) return 7;
        if (s.download == 1) return s.breaker != 0 ? 5 : _radioShown == 5 || _radioShown == 6 ? 6 : 4;   // 6 = 차단기 뒤에 다시 이어짐
        if (s.statusChecked) return 3;
        if (s.bridgeOpen) return 2;
        return AllOn(s, AllServersMask) ? 1 : 0;
    }

    string RadioLine(int step)
    {
        bool solo = FloorMission.LivingPlayers() <= 1;
        switch (step)
        {
            case 0: return "중앙 통제 구역이야. 탈출선을 띄우려면 여기서 항로 데이터를 구해야 해. 먼저 서버 관리실의 꺼진 서버 3대를 켜자. 하나를 켜면 " + serverWindowSeconds.ToString("0") + "초 안에 나머지도 켜야 해.";
            case 1: return solo ? "서버가 살아났어. 이제 함교야. 동쪽과 북쪽 문에 레버가 있는데, 혼자면 하나를 당겨서 고정하고 반대쪽을 당기면 돼."
                                : "서버가 살아났어. 보안실 감시 화면도 켜졌으니 한 명은 거기서 길을 봐 줘. 나머지는 함교의 동쪽, 북쪽 레버를 같이 당기자.";
            case 2: return "함교가 열렸어. 안에서 함선 상태를 확인하자.";
            case 3: return "격납고가 잠겨 있네. 항로 데이터를 1층으로 보내면 풀릴 거야. 데이터 보관실 단말에서 전송을 시작하자." + (solo ? "" : " 차단기가 말썽일 수 있으니 한 명은 먼저 보안실 화면 앞에 가 있어 줘.");
            case 4: return "전송이 시작됐어. 단말은 지키지 않아도 돼. 대신 중간에 차단기가 내려갈 수 있어. " + (solo ? "내려가면 어느 방인지 알려 줄게." : "한 명은 보안실 화면을 보고 있어 줘.");
            case 5: return solo ? "차단기가 내려갔어! " + BreakerPlace(State.breaker - 1) + " 쪽이야. 가서 다시 올려."
                                : "차단기가 내려갔어! 보안실 화면에 위치가 떠. 어느 방인지 불러 주면 가까운 사람이 갈게.";
            case 6: return "전송이 다시 이어지고 있어. 또 내려갈 수 있으니 방심하지 마.";
            case 7: return "데이터가 준비됐어. 중앙 관제실 콘솔에서 최종 전송만 하면 돼. 경보가 울릴 테니 A든 B든 어느 계단으로 뛸지 먼저 정하자.";
            case 8: return "경보다! 놈들이 콘솔로 몰려올 거야. 계단 문은 전송이 끝나야 열려. 그때까지 피하거나 숨어서 버텨.";
            default: return solo ? "전송 끝! 가까운 계단으로 뛰어!" : "전송 끝! 계단으로 뛰어! 첫 사람이 들어간 쪽으로 다 모여야 해. " + escapeWaitSeconds.ToString("0") + "초 뒤엔 문이 닫혀. 밖에 남으면 끝이야.";
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.2f, 0.15f, 0.5f);
        Gizmos.DrawWireCube(securityRoom.center, securityRoom.size);
        Gizmos.DrawWireCube(bridgeRoom.center, bridgeRoom.size);
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.5f);
        Gizmos.DrawWireCube(dataRoom.center, dataRoom.size);
    }
}
