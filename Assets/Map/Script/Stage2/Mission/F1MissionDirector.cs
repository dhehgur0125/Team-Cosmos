using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Monster;
using VoidLast.Player;

/// <summary>
/// 1층(보조 우주선 격납고) "탈출 질주" 진행과 탈출 판정. 게임의 마지막 층. (개편 11-나, 2026-12-04)
///
/// 1. 준비 (짧게, 순서 없음)
///    · 연료 접속실에서 연료 라인을 연결한다.
///    · 화물 적재실(SW)과 지상 정비 구역(S)의 고정 장치 2개를 푼다. 한쪽을 풀고 10초 안에 다른 쪽도 (혼자 살아 있으면 시간 제한 없음).
///    · 해치에 쓸 배터리 1개를 팀이 들고 있어야 발사 시퀀스를 시작할 수 있다. 팀의 마지막 배터리로는 장비를 충전할 수 없고(MustKeepBattery),
///      그래도 1층에 배터리가 하나도 없으면 관제실 콘솔(발사 뒤엔 해치) 옆에 하나 놓인다(EnsureBatteryExists). (2026-12-24)
/// 2. 발사 시퀀스: 발사 관제실(NE) 콘솔 → 경보(관제실에서 소음·눈 있는 대형도 옴), 격납고 문 열림, 잠들어 있던 눈 없는 대형이 깨어남,
///    탈출선 출발 카운트다운(launchSeconds). 그동안 동시 추격 수 제한이 풀린다(EscapeRush).
/// 3. 질주: 관제실 → 베이 복도 → 계단 → 격납 베이 → 탈출선 발판
///    · 격벽 1 (베이 복도): 옆 레버를 F로 누르고 있는 동안만 열린다. 손을 떼면 3초 뒤 닫힌다 (마지막 대원은 손을 떼고 그 사이 통과).
///    · 격벽 2 (계단 중간 매복 구간): 길은 하나. 발사 순간 학습 AI가 팀 성향을 보고 촉수형 매복 자리를 고른다
///      (달려서 돌파하는 팀 → 계단 중간, 숨고 조심하는 팀 → 탈출선 해치 앞). 개구리는 계단참에 늘 매복.
///    · 탈출선 해치 (격벽 3): 전원이 끊겨 있어 배터리 1개를 꽂아야 열린다.
/// 4. 탑승: 해치 안(탑승 구역)은 몬스터가 노리지 못한다. 살아 있는 대원이 모두 타면 F로 바로 출발.
///    카운트다운이 끝나면 해치가 닫히고 출발한다 — 밖의 대원은 남겨진다. 1명 이상 탔으면 탈출 성공, 아무도 못 탔으면 게임 오버.
///
/// 멀티플레이: 판정은 방장(서버)만 하고 상태는 모든 대원에게 동기화된다. 오프라인(씬을 바로 실행)에서도 같은 규칙으로 진행한다.
/// 장치·문·몬스터 배치는 메뉴 Tools/VOID LAST/Multiplayer/6d Build F1 Mission (F1MissionSetup).
/// </summary>
[DisallowMultipleComponent]
public sealed class F1MissionDirector : NetworkBehaviour, IFloorMission, IFloorMissionGoals
{
    public enum Phase : byte { Prepare = 0, Launch = 1, Escaped = 3, Failed = 4, Missed = 5 }
    public enum Ambush : byte { None = 0, Stairs = 1, Hatch = 2 }

    public struct MissionState : INetworkSerializable, IEquatable<MissionState>
    {
        public byte phase;
        public bool fuelLinked;
        public byte clamps;          // 풀린 고정 장치 (비트)
        public byte clampSeconds;    // 한쪽만 풀렸을 때 남은 시간(초). 0 = 시간 제한 없음
        public bool hangarOpen;
        public ushort countdown;     // 탈출선 출발까지 남은 시간(초)
        public byte bulkhead;        // 격벽 1: 0 닫힘, 1 레버를 누르는 중(열림), 2 손을 뗌(곧 닫힘)
        public byte bulkheadGrace;   // 손을 뗀 뒤 닫힐 때까지 남은 시간(0.1초 단위)
        public bool hatchOpen;       // 격벽 3: 탈출선 해치에 배터리를 꽂음
        public byte boardIn, boardNeed;
        public byte ambush;          // 학습 AI가 고른 매복 자리 (Ambush)

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref phase);
            s.SerializeValue(ref fuelLinked);
            s.SerializeValue(ref clamps);
            s.SerializeValue(ref clampSeconds);
            s.SerializeValue(ref hangarOpen);
            s.SerializeValue(ref countdown);
            s.SerializeValue(ref bulkhead);
            s.SerializeValue(ref bulkheadGrace);
            s.SerializeValue(ref hatchOpen);
            s.SerializeValue(ref boardIn);
            s.SerializeValue(ref boardNeed);
            s.SerializeValue(ref ambush);
        }

        public bool Equals(MissionState o) =>
            phase == o.phase && fuelLinked == o.fuelLinked && clamps == o.clamps && clampSeconds == o.clampSeconds && hangarOpen == o.hangarOpen &&
            countdown == o.countdown && bulkhead == o.bulkhead && bulkheadGrace == o.bulkheadGrace && hatchOpen == o.hatchOpen &&
            boardIn == o.boardIn && boardNeed == o.boardNeed && ambush == o.ambush;
    }

    [Header("장치")]
    public MissionInteractable fuelLine;
    [Tooltip("고정 장치 (MissionInteractable.index = 배열 순서)")]
    public MissionInteractable[] clamps;
    [Tooltip("발사 관제실 콘솔: 발사 시퀀스 시작")]
    public MissionInteractable hangarConsole;
    [Tooltip("격벽 1 레버 (index 0 = 관제실 쪽, 1 = 계단 쪽)")]
    public MissionInteractable[] bulkheadLevers;
    [Tooltip("격벽 3: 탈출선 해치 (배터리 꽂기)")]
    public MissionInteractable shipHatch;

    [Header("문")]
    [Tooltip("격납고 문 (관제실 → 베이 복도, 발사 시퀀스에 열림)")]
    public F2MissionDirector.LockdownDoor[] hangarDoors;
    [Tooltip("격벽 1 (베이 복도 중간)")]
    public F2MissionDirector.LockdownDoor[] bulkheadDoors;
    [Min(0.2f)] public float doorSeconds = 2.2f;
    [Min(0.1f)] public float bulkheadDoorSeconds = 0.7f;
    [Tooltip("탈출선 탑승문 문짝 (닫힌 자리에서 열린 자리로 미끄러짐)")]
    public Transform hatchLeafL, hatchLeafR, hatchLeafLOpen, hatchLeafROpen;
    [Min(0.1f)] public float hatchSeconds = 1.2f;

    [Header("구역 (월드 좌표)")]
    [Tooltip("탈출선 탑승 구역 (해치 안 선내). 해치가 열리면 몬스터가 이 안의 대원을 노리지 못한다")]
    public Bounds boardZone = new Bounds(new Vector3(0.5f, -20.5f, -141.4f), new Vector3(7.4f, 7f, 10f));

    [Header("몬스터")]
    [Tooltip("발사 시퀀스 전까지 잠들어 있는 몬스터 (눈 없는 대형). 경보에 깨어난다")]
    public GameObject[] sleepUntilAlarm;
    [Tooltip("학습 AI가 고른 자리로 옮겨 매복하는 촉수형 (발사 전까지 잠듦)")]
    public BlindMonsterAI ambusher;
    [Tooltip("매복 자리: 계단 중간 (달려서 돌파하는 팀)")]
    public Transform[] stairsAmbushPoints;
    [Tooltip("매복 자리: 탈출선 해치 앞 (숨고 조심하는 팀 · 고정 AI)")]
    public Transform[] hatchAmbushPoints;

    [Header("규칙")]
    [Tooltip("고정 장치 한쪽을 푼 뒤 다른 쪽을 풀어야 하는 시간(초). 대원이 한 명뿐이면 적용하지 않는다")]
    [Min(1f)] public float clampWindow = 10f;
    [Tooltip("발사 시퀀스부터 탈출선 출발까지(초). 관제실 → 탈출선 약 175m, 걸어서 40초 남짓")]
    [Min(20f)] public float launchSeconds = 120f;
    [Tooltip("경보가 울리는 시간(초). 4초마다 관제실에서 소음 + 눈 있는 몬스터에게 위치 알림")]
    [Min(4f)] public float alarmSeconds = 20f;
    [Min(5f)] public float alarmNoiseRadius = 60f;
    [Tooltip("격벽 1 레버에서 손을 뗀 뒤 문이 닫힐 때까지(초)")]
    [Min(0.5f)] public float leverGrace = 3f;
    [Tooltip("모두 탄 뒤 F를 누르고 있어야 하는 시간(초)")]
    [Min(0.2f)] public float departHoldSeconds = 1.2f;

    [Header("UI")]
    public TMP_FontAsset font;

    public static F1MissionDirector Instance { get; private set; }

    const float SirenSeconds = 4f;
    readonly NetworkVariable<MissionState> _net = new NetworkVariable<MissionState>();
    readonly List<FpsHealth> _players = new List<FpsHealth>();
    readonly float[] _leverSeen = { -99f, -99f };
    MissionState _offline, _shown;
    bool _shownInit, _endingShown, _departRequested, _monstersSlept;
    float _clampTimer, _launchLeft, _alarmEnd, _nextPulse, _graceEnd, _cooldown, _hold, _nextLeverPulse, _sirenUntil, _nextSiren;
    float _batteryCheck, _batteryMissing;
    float _tLaunch = -1f, _tBulkhead = -1f, _tHatch = -1f;
    string _lastVisualKey, _ambushReason = "";
    Vector3 _hatchLClosed, _hatchRClosed;
    float _hatchT;
    MissionHud _hud;
    AudioClip _clankClip, _alarmClip, _sirenClip;

    public MissionState State => IsSpawned ? _net.Value : _offline;
    /// <summary>판정을 맡는 쪽인지 (방장 또는 오프라인)</summary>
    bool Judges => !IsSpawned || IsServer;
    int ClampCount => clamps != null ? clamps.Length : 0;
    int AllClampsMask => (1 << ClampCount) - 1;
    static bool AllClamps(MissionState s, int mask) => mask != 0 && (s.clamps & mask) == mask;
    static bool Prepared(MissionState s, int mask) => s.fuelLinked && AllClamps(s, mask);
    static bool Running(MissionState s) => s.phase == (byte)Phase.Launch;
    static bool Ended(MissionState s) => s.phase >= (byte)Phase.Escaped;

    /// <summary>1층에는 내려갈 층이 없다</summary>
    public bool ExitUnlocked => false;
    public bool IsInLockedArea(Vector3 point) => false;

    /// <summary>스캐너 길 안내: 준비 중엔 할 수 있는 장치, 발사 시퀀스 중엔 탈출선 해치(배터리 필요) → 탑승 구역</summary>
    public void CollectGoals(FpsHealth me, List<MissionGoal> goals)
    {
        var s = State;
        if (Running(s))
        {
            if (s.hatchOpen) { goals.Add(new MissionGoal { point = boardZone.center, label = "탈출선 탑승" }); return; }
            FloorMission.AddDevices(this, goals, d => d.kind == MissionInteractable.Kind.ShipHatch, "탈출선 해치 (배터리)");
            var inv = me != null ? me.GetComponent<FpsInventory>() : null;
            if (inv == null || !inv.HasItem(FarmingItemKind.Battery)) FloorMission.AddPickups(this, goals, FarmingItemKind.Battery, "배터리 (해치용)");
            return;
        }
        if (s.phase != (byte)Phase.Prepare) return;
        FloorMission.AddDevices(this, goals, d => Available(d, s, me, out _));
        if (TeamBatteries() == 0) FloorMission.AddPickups(this, goals, FarmingItemKind.Battery, "배터리 (해치용)");
    }

    /// <summary>1층에서 해치를 열기 전, 팀에 배터리가 하나만 남았는지 → 그 배터리로는 장비를 충전하지 못한다 (FpsBatteryCharge)</summary>
    public static bool MustKeepBattery
    {
        get
        {
            if (Instance == null) return false;
            var s = Instance.State;
            return !s.hatchOpen && !Ended(s) && TeamBatteries() <= 1;
        }
    }

    /// <summary>우리 팀이 들고 있는 배터리 수</summary>
    static int TeamBatteries()
    {
        int n = 0;
        if (Stage2NetworkBootstrap.IsOnline)
        {
            foreach (var p in FpsNetworkPlayer.All) if (p != null && p.Inventory != null) n += p.Inventory.Batteries;
            return n;
        }
        var me = LocalPlayer();
        var inventory = me != null ? me.GetComponent<FpsInventory>() : null;
        return inventory != null ? inventory.Batteries : 0;
    }

    /// <summary>안전장치: 해치를 열기 전인데 팀에도 1층에도 배터리가 하나도 없으면 콘솔(발사 뒤엔 해치) 옆에 하나 놓는다</summary>
    void EnsureBatteryExists(MissionState s, float dt)
    {
        if (s.hatchOpen || Ended(s)) { _batteryMissing = 0f; return; }
        _batteryCheck -= dt;
        if (_batteryCheck > 0f) return;
        _batteryCheck = 1f;
        bool exists = TeamBatteries() > 0;
        if (!exists)
            foreach (var p in FindObjectsByType<FpsWorldPickup>(FindObjectsSortMode.None))
                if (p.Item == FarmingItemKind.Battery && !p.IsClaimed && p.isActiveAndEnabled) { exists = true; break; }
        if (exists) { _batteryMissing = 0f; return; }
        _batteryMissing += 1f;
        if (_batteryMissing < 4f) return;   // 떨어뜨리기·줍기가 화면마다 맞춰지는 동안 기다림
        _batteryMissing = 0f;
        var device = Running(s) ? shipHatch : hangarConsole;
        if (device == null) return;
        // 장치 앞(장치에서 가장 가까운 걸을 수 있는 바닥) 위에서 떨어뜨린다
        Vector3 at = device.transform.position;
        if (NavMesh.SamplePosition(at, out var hit, 4f, NavMesh.AllAreas)) at = hit.position;
        at += Vector3.up * 0.6f;
        if (IsSpawned)
        {
            var registry = FindAnyObjectByType<NetworkPickupRegistry>();
            if (registry != null) registry.ServerSpawnDrop(FarmingItemKind.Battery, at);
        }
        else
        {
            var prefab = FarmingItems.PickupPrefab(FarmingItemKind.Battery);
            if (prefab != null) Instantiate(prefab, at, Quaternion.identity).ConfigureDrop(null);
        }
        Debug.Log("[F1Mission] 1층에 배터리가 하나도 없어 다시 놓음: " + device.name + " " + at);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    void Awake()
    {
        Instance = this;
        clampWindow = GameBalance.SyncWindow;
        FloorMission.Register(this);
        if (hangarDoors != null) foreach (var d in hangarDoors) if (d != null && d.leaf != null) d.closedPos = d.leaf.position;
        if (bulkheadDoors != null) foreach (var d in bulkheadDoors) if (d != null && d.leaf != null) d.closedPos = d.leaf.position;
        if (hatchLeafL != null) _hatchLClosed = hatchLeafL.position;
        if (hatchLeafR != null) _hatchRClosed = hatchLeafR.position;
        _clankClip = F2MissionDirector.MakeClank();
        _alarmClip = F2MissionDirector.MakeAlarm();
        _sirenClip = F3MissionDirector.MakeSiren();
        AdaptiveChaseDirector.EscapeRush = false;
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        FloorMission.Unregister(this);
        AdaptiveChaseDirector.EscapeRush = false;
        StairSafeZone.ExtraSafe = null;
        if (_endingShown) FpsHealth.DamageBlocked = false;
        base.OnDestroy();
    }

    void Start()
    {
        _hud = new MissionHud(transform, font, "1층 · 보조 우주선 격납고");
        ApplyVisuals(State, true);
    }

    void SetState(MissionState s)
    {
        if (IsSpawned) { if (IsServer && !_net.Value.Equals(s)) _net.Value = s; }
        else _offline = s;
    }

    void Update()
    {
        if (Judges) { SleepMonsters(); Simulate(Time.deltaTime); }
        var s = State;
        ApplyVisuals(s, false);
        AnimateDoors(hangarDoors, s.hangarOpen, doorSeconds);
        AnimateDoors(bulkheadDoors, Running(s) && s.bulkhead != 0, bulkheadDoorSeconds);
        AnimateHatch(Running(s) && s.hatchOpen);
        AdaptiveChaseDirector.EscapeRush = Running(s);
        StairSafeZone.ExtraSafe = s.hatchOpen && !Ended(s) ? boardZone : (Bounds?)null;
        AnnounceChanges(s);
        if (Running(s)) { if (!GameOverScreen.IsShowing && !_endingShown) GameSounds.PlayMusic(GameSound.MusicEscape, 4f); }
        else GameSounds.StopMusic(GameSound.MusicEscape, 1.5f);
        Sirens();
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
    bool Aboard(FpsHealth h) => Alive(h) && boardZone.Contains(h.transform.position + Vector3.up);

    void Simulate(float dt)
    {
        var s = State;
        if (Ended(s)) return;
        CollectPlayers();
        int alive = 0;
        foreach (var p in _players) if (Alive(p)) alive++;

        // 실패: 대원이 있었는데 모두 사망 (게임 오버 화면은 GameOverScreen이 띄운다)
        if (_players.Count > 0 && alive == 0) { s.phase = (byte)Phase.Failed; SetState(s); return; }

        EnsureBatteryExists(s, dt);

        // 고정 장치: 한쪽만 풀린 상태로 시간이 지나면 다시 잠긴다 (대원이 한 명뿐이면 시간 제한 없음)
        int mask = AllClampsMask;
        if (s.clamps != 0 && !AllClamps(s, mask))
        {
            if (alive >= 2)
            {
                _clampTimer -= dt;
                if (_clampTimer <= 0f) { s.clamps = 0; s.clampSeconds = 0; }
                else s.clampSeconds = (byte)Mathf.Clamp(Mathf.CeilToInt(_clampTimer), 1, 255);
            }
            else { _clampTimer = clampWindow; s.clampSeconds = 0; }
        }
        else s.clampSeconds = 0;

        if (Running(s))
        {
            _launchLeft -= dt;
            s.countdown = (ushort)Mathf.Max(0, Mathf.CeilToInt(_launchLeft));

            // 경보: 관제실에서 소음 + 눈 있는 몬스터에게 위치 알림
            if (Time.time < _alarmEnd && Time.time >= _nextPulse && hangarConsole != null)
            {
                _nextPulse = Time.time + SirenSeconds;
                GunNoise.Emit(hangarConsole.transform.position, alarmNoiseRadius);
                foreach (var eyed in FindObjectsByType<EyedMonsterAI>(FindObjectsSortMode.None)) eyed.Alert(hangarConsole.transform.position);
            }

            // 격벽 1: 레버를 누르는 동안 열림, 손을 떼면 leverGrace초 뒤 닫힘
            bool held = Time.time - _leverSeen[0] < 0.35f || Time.time - _leverSeen[1] < 0.35f;
            if (held) { s.bulkhead = 1; s.bulkheadGrace = 0; _graceEnd = Time.time + leverGrace; }
            else if (Time.time < _graceEnd) { s.bulkhead = 2; s.bulkheadGrace = (byte)Mathf.Clamp(Mathf.CeilToInt((_graceEnd - Time.time) * 10f), 1, 255); }
            else { s.bulkhead = 0; s.bulkheadGrace = 0; }

            // 탑승
            int inside = 0;
            if (s.hatchOpen) foreach (var p in _players) if (Aboard(p)) inside++;
            s.boardIn = (byte)Mathf.Min(255, inside);
            s.boardNeed = (byte)Mathf.Min(255, alive);
            bool allAboard = alive > 0 && inside >= alive;
            if (_departRequested && !allAboard) _departRequested = false;
            if ((_departRequested && allAboard) || _launchLeft <= 0f) { Depart(ref s); }
        }
        SetState(s);
    }

    /// <summary>탈출선 출발: 안에 있는 대원만 탈출. 아무도 없으면 게임 오버</summary>
    void Depart(ref MissionState s)
    {
        var escaped = new List<string>();
        var left = new List<string>();
        foreach (var p in _players)
        {
            if (p == null) continue;
            (s.hatchOpen && Aboard(p) ? escaped : left).Add(NameOf(p));
        }
        s.phase = escaped.Count > 0 ? (byte)Phase.Escaped : (byte)Phase.Missed;
        s.countdown = (ushort)Mathf.Max(0, Mathf.CeilToInt(_launchLeft));
        _departRequested = false;
        RecordProgress(s, escaped.Count, left.Count);
        string a = string.Join("\n", escaped), b = string.Join("\n", left);
        Debug.Log("[F1Mission] 탈출선 출발 · 탄 대원 " + escaped.Count + " · 남겨진 대원 " + left.Count);
        if (IsSpawned) EndingRpc(a, b, escaped.Count == 0);
        else ShowEnding(a, b, escaped.Count == 0);
    }

    static string NameOf(FpsHealth h)
    {
        if (Stage2NetworkBootstrap.IsOnline)
        {
            foreach (var np in FpsNetworkPlayer.All)
                if (np != null && np.Health == h) return string.IsNullOrEmpty(np.Nickname) ? "대원" : np.Nickname;
            return "대원";
        }
        return PlayerPrefs.GetString("VL_Nickname", "대원");
    }

    [Rpc(SendTo.Everyone)]
    void EndingRpc(string escaped, string left, bool missed) => ShowEnding(escaped, left, missed);

    /// <summary>발사 시퀀스 전까지 눈 없는 대형·매복 촉수형을 재운다 (방장·오프라인만, 한 번)</summary>
    void SleepMonsters()
    {
        if (_monstersSlept || Running(State) || Ended(State)) return;
        _monstersSlept = true;
        if (sleepUntilAlarm != null) foreach (var m in sleepUntilAlarm) SetAwake(m, false);
        if (ambusher != null) SetAwake(ambusher.gameObject, false);
    }

    static void SetAwake(GameObject monster, bool awake)
    {
        if (monster == null) return;
        foreach (var ai in monster.GetComponents<MonoBehaviour>())
            if (ai is BlindMonsterAI || ai is BlindLargeMonsterAI || ai is EyedMonsterAI || ai is FrogMonsterAI) ai.enabled = awake;
        var agent = monster.GetComponent<NavMeshAgent>();
        if (agent != null && agent.isOnNavMesh) { if (!awake) agent.ResetPath(); agent.isStopped = !awake; }
    }

    /// <summary>발사 시퀀스: 잠든 몬스터를 깨우고, 학습 AI가 팀 성향을 보고 촉수형 매복 자리를 고른다</summary>
    void ReleaseMonsters(ref MissionState s)
    {
        if (sleepUntilAlarm != null) foreach (var m in sleepUntilAlarm) SetAwake(m, true);
        bool runs = AdaptiveChaseDirector.TeamRuns(out _ambushReason);
        var points = runs ? stairsAmbushPoints : hatchAmbushPoints;
        s.ambush = (byte)(runs ? Ambush.Stairs : Ambush.Hatch);
        if (ambusher != null && points != null && points.Length > 0 && points[0] != null)
        {
            ambusher.SetWanderPoints(points);
            var agent = ambusher.GetComponent<NavMeshAgent>();
            if (agent != null) agent.Warp(points[0].position); else ambusher.transform.position = points[0].position;
            SetAwake(ambusher.gameObject, true);
        }
        Debug.Log("[F1Mission] 매복 자리: " + (runs ? "계단 중간 (달려서 돌파하는 팀)" : "탈출선 해치 앞 (숨고 조심하는 팀)") + " · " + _ambushReason);
    }

    // ================================================================== 상호작용 요청
    void Request(MissionInteractable device, FpsHealth who)
    {
        if (Judges) TryApply(device.kind, device.index, who != null ? who.transform.position : Vector3.zero, who != null, who != null ? who.GetComponent<FpsInventory>() : null, IsSpawned ? NetworkManager.LocalClientId : 0);
        else InteractRpc((byte)device.kind, (byte)device.index);
    }

    [Rpc(SendTo.Server)]
    void InteractRpc(byte kind, byte index, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        var player = FpsNetworkPlayer.FindByClient(sender);
        if (player == null || player.Health == null || player.Health.IsDead) return;
        TryApply((MissionInteractable.Kind)kind, index, player.transform.position, true, player.Inventory, sender);
    }

    MissionInteractable Device(MissionInteractable.Kind kind, int index)
    {
        switch (kind)
        {
            case MissionInteractable.Kind.FuelLine: return fuelLine;
            case MissionInteractable.Kind.HoldClamp: return clamps != null && index >= 0 && index < clamps.Length ? clamps[index] : null;
            case MissionInteractable.Kind.HangarConsole: return hangarConsole;
            case MissionInteractable.Kind.BulkheadLever: return bulkheadLevers != null && index >= 0 && index < bulkheadLevers.Length ? bulkheadLevers[index] : null;
            case MissionInteractable.Kind.ShipHatch: return shipHatch;
            default: return null;
        }
    }

    bool Near(MissionInteractable device, Vector3 from, bool checkDistance)
    {
        if (device == null) return false;
        if (!checkDistance) return true;
        var box = device.GetComponent<Collider>();
        Vector3 point = box != null ? box.ClosestPoint(from) : device.transform.position;
        return Vector3.Distance(from, point) <= device.maxDistance + 2.5f;
    }

    void TryApply(MissionInteractable.Kind kind, int index, Vector3 from, bool checkDistance, FpsInventory inventory, ulong clientId)
    {
        var device = Device(kind, index);
        if (!Near(device, from, checkDistance)) return;
        var s = State;
        int mask = AllClampsMask;
        bool usedBattery = false;
        switch (kind)
        {
            case MissionInteractable.Kind.FuelLine:
                if (s.phase != (byte)Phase.Prepare || s.fuelLinked) return;
                s.fuelLinked = true;
                break;
            case MissionInteractable.Kind.HoldClamp:
                if (s.phase != (byte)Phase.Prepare) return;
                int bit = 1 << index;
                if ((s.clamps & bit) != 0) return;
                if (s.clamps == 0) _clampTimer = clampWindow;   // 첫 번째를 푼 순간부터 시간을 잰다
                s.clamps |= (byte)bit;
                break;
            case MissionInteractable.Kind.HangarConsole:
                if (s.phase != (byte)Phase.Prepare || !Prepared(s, mask) || TeamBatteries() == 0) return;
                s.phase = (byte)Phase.Launch;
                s.hangarOpen = true;
                _launchLeft = launchSeconds;
                s.countdown = (ushort)Mathf.CeilToInt(launchSeconds);
                _alarmEnd = Time.time + alarmSeconds;
                _nextPulse = 0f;
                ReleaseMonsters(ref s);
                break;
            case MissionInteractable.Kind.ShipHatch:
                if (!Running(s) || s.hatchOpen || inventory == null || !inventory.HasItem(FarmingItemKind.Battery)) return;
                s.hatchOpen = true;
                usedBattery = true;
                break;
            default:
                return;
        }
        SetState(s);
        if (usedBattery) ConsumeItem(inventory, FarmingItemKind.Battery, clientId);
    }

    /// <summary>장치에 쓴 물건을 그 대원의 인벤토리에서 없앤다 (인벤토리는 대원 본인 화면이 관리한다)</summary>
    void ConsumeItem(FpsInventory inventory, FarmingItemKind kind, ulong clientId)
    {
        if (!IsSpawned || clientId == NetworkManager.LocalClientId) inventory.RemoveOneByNetwork(kind);
        else ConsumeItemRpc((byte)kind, RpcTarget.Single(clientId, RpcTargetUse.Temp));
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void ConsumeItemRpc(byte kind, RpcParams rpcParams = default)
    {
        var local = FpsNetworkPlayer.Local;
        if (local != null && local.Inventory != null) local.Inventory.RemoveOneByNetwork((FarmingItemKind)kind);
    }

    /// <summary>격벽 1 레버를 누르고 있다는 신호 (0.15초마다)</summary>
    void PullLever(int index, FpsHealth who)
    {
        if (Judges) { if (Near(Device(MissionInteractable.Kind.BulkheadLever, index), who != null ? who.transform.position : Vector3.zero, who != null)) _leverSeen[index & 1] = Time.time; }
        else LeverRpc((byte)index);
    }

    [Rpc(SendTo.Server)]
    void LeverRpc(byte index, RpcParams rpcParams = default)
    {
        var player = FpsNetworkPlayer.FindByClient(rpcParams.Receive.SenderClientId);
        if (player == null || player.Health == null || player.Health.IsDead) return;
        if (Near(Device(MissionInteractable.Kind.BulkheadLever, index), player.transform.position, true)) _leverSeen[index & 1] = Time.time;
    }

    /// <summary>모두 탔을 때 F: 출발</summary>
    void RequestDepart(FpsHealth who)
    {
        if (Judges) { if (who != null && Aboard(who)) _departRequested = true; }
        else DepartRpc();
    }

    [Rpc(SendTo.Server)]
    void DepartRpc(RpcParams rpcParams = default)
    {
        var player = FpsNetworkPlayer.FindByClient(rpcParams.Receive.SenderClientId);
        if (player != null && player.Health != null && Aboard(player.Health)) _departRequested = true;
    }

    // ================================================================== 내 화면: F 길게 누르기
    static FpsHealth LocalPlayer()
    {
        if (Stage2NetworkBootstrap.IsOnline) return FpsNetworkPlayer.Local != null ? FpsNetworkPlayer.Local.Health : null;
        var cam = Camera.main;
        return cam != null ? cam.GetComponentInParent<FpsHealth>() : null;
    }

    const string Need = "<color=#FCA5A5>";

    /// <summary>지금 이 장치를 쓸 수 있는지. 못 쓰면 reason에 이유(화면 안내)</summary>
    bool Available(MissionInteractable d, MissionState s, FpsHealth me, out string reason)
    {
        reason = null;
        var inventory = me != null ? me.GetComponent<FpsInventory>() : null;
        int mask = AllClampsMask;
        bool prepare = s.phase == (byte)Phase.Prepare;
        switch (d.kind)
        {
            case MissionInteractable.Kind.FuelLine:
                if (s.fuelLinked) { reason = "연료 라인 연결 완료"; return false; }
                return prepare;
            case MissionInteractable.Kind.HoldClamp:
                if ((s.clamps & (1 << d.index)) != 0) { reason = AllClamps(s, mask) ? "고정 장치 해제 완료" : "고정 장치 풀림 · " + (s.clampSeconds > 0 ? "<b>" + s.clampSeconds + "초</b> 안에 다른 쪽도 풀어야 합니다" : "다른 쪽도 풀어야 합니다"); return false; }
                return prepare;
            case MissionInteractable.Kind.HangarConsole:
                if (!prepare) { reason = Running(s) ? "발사 시퀀스 진행 중 · 격납 베이의 탈출선으로 달리십시오" : ""; return false; }
                if (!Prepared(s, mask)) { reason = Need + "발사 준비가 덜 되었습니다</color> · 연료 라인과 고정 장치 2개를 먼저 끝내십시오"; return false; }
                if (TeamBatteries() == 0) { reason = Need + "탈출선 해치에 쓸 배터리가 없습니다</color> · 배터리 1개를 챙긴 뒤 시작하십시오"; return false; }
                return true;
            case MissionInteractable.Kind.HangarDoor:
                reason = s.hangarOpen ? "" : Need + "잠김</color> · 발사 관제실 콘솔에서 발사 시퀀스를 시작해야 열립니다";
                return false;
            case MissionInteractable.Kind.BulkheadLever:
                if (!Running(s)) { reason = Need + "전원 없음</color> · 발사 시퀀스가 시작되면 움직입니다"; return false; }
                return true;
            case MissionInteractable.Kind.Bulkhead:
                reason = !Running(s) ? Need + "격벽 잠김</color>" : s.bulkhead != 0 ? "" : Need + "격벽</color> · 옆 레버를 누르고 있는 동안만 열립니다";
                return false;
            case MissionInteractable.Kind.ShipHatch:
                if (s.hatchOpen) { reason = Ended(s) ? "" : "해치 열림 · 안으로 들어가십시오"; return false; }
                if (!Running(s)) { reason = Need + "탈출선 전원 꺼짐</color>"; return false; }
                if (inventory == null || !inventory.HasItem(FarmingItemKind.Battery)) { reason = Need + "배터리 1개가 필요합니다</color> · 해치 전원이 끊겨 있습니다"; return false; }
                return true;
        }
        reason = "";
        return false;
    }

    static string Clock(int seconds) => (seconds / 60) + ":" + (seconds % 60).ToString("00");

    void LocalInteraction(MissionState s)
    {
        MissionInteractable target = null;
        string prompt = "";
        float progress = 0f;
        var me = LocalPlayer();
        var cam = Camera.main;
        _cooldown -= Time.deltaTime;
        bool canAct = me != null && !me.IsDead && cam != null && Cursor.lockState == CursorLockMode.Locked && !FloorTransition.InCutscene;
        if (canAct)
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

        bool interact = GameKeys.Held(GameAction.Interact);
        string key = "[" + GameKeys.Label(GameAction.Interact) + "] ";
        if (canAct && Running(s) && s.hatchOpen && boardZone.Contains(me.transform.position + Vector3.up))
        {
            // 탈출선 안: 모두 탔으면 F로 출발
            if (s.boardIn >= s.boardNeed && s.boardNeed > 0)
            {
                if (interact && _cooldown <= 0f)
                {
                    _hold += Time.deltaTime;
                    if (_hold >= departHoldSeconds) { _hold = 0f; _cooldown = 1f; RequestDepart(me); }
                }
                else _hold = 0f;
                progress = _hold / departHoldSeconds;
                prompt = key + "길게 눌러 탈출선 출발";
            }
            else
            {
                _hold = 0f;
                prompt = "탑승 " + s.boardIn + " / " + s.boardNeed + "명 · 모두 타면 출발할 수 있습니다 · <color=#FCA5A5>" + Clock(s.countdown) + " 뒤 자동 출발</color>";
            }
        }
        else if (target == null) _hold = 0f;
        else if (!Available(target, s, me, out var reason)) { _hold = 0f; prompt = reason ?? ""; }
        else if (target.kind == MissionInteractable.Kind.BulkheadLever)
        {
            // 누르고 있는 동안만 열림 (방장에게 0.15초마다 알림)
            _hold = 0f;
            if (interact && Time.time >= _nextLeverPulse) { _nextLeverPulse = Time.time + 0.15f; PullLever(target.index, me); }
            progress = s.bulkhead == 1 ? 1f : s.bulkhead == 2 ? s.bulkheadGrace / (leverGrace * 10f) : 0f;
            prompt = interact
                ? "격벽 열림 · 동료가 지나갈 때까지 누르고 있기 · <color=#FCD34D>손을 떼면 " + leverGrace.ToString("0") + "초 뒤 닫힙니다</color>"
                : key + "누르고 있기 · 격벽 열기";
        }
        else
        {
            if (interact && _cooldown <= 0f)
            {
                _hold += Time.deltaTime;
                if (_hold >= target.holdSeconds) { _hold = 0f; _cooldown = 0.6f; Request(target, me); }
            }
            else _hold = 0f;
            progress = _hold / target.holdSeconds;
            prompt = key + "길게 눌러 " + target.actionLabel;
        }
        if (_hud != null) _hud.SetPrompt(prompt, progress);
    }

    // ================================================================== 장치 표시등 / 문 / 알림
    void ApplyVisuals(MissionState s, bool force)
    {
        string key = s.fuelLinked + "|" + s.clamps + "|" + s.hangarOpen + "|" + s.phase + "|" + s.bulkhead + "|" + s.hatchOpen;
        if (!force && key == _lastVisualKey) return;
        _lastVisualKey = key;
        int mask = AllClampsMask;
        bool prepared = Prepared(s, mask);
        bool running = Running(s);
        if (fuelLine != null) { if (s.fuelLinked) fuelLine.SetStatus(MissionHud.Green, 1.2f); else fuelLine.SetStatus(MissionHud.Amber, 1.4f, 2f); }
        if (clamps != null)
            for (int i = 0; i < clamps.Length; i++)
            {
                if (clamps[i] == null) continue;
                bool released = (s.clamps & (1 << i)) != 0;
                if (AllClamps(s, mask)) clamps[i].SetStatus(MissionHud.Green, 1.2f);
                else if (released) clamps[i].SetStatus(MissionHud.Amber, 2.2f, 6f);
                else clamps[i].SetStatus(MissionHud.Red, 1.6f, 2f);
            }
        if (hangarConsole != null)
        {
            if (s.hangarOpen) hangarConsole.SetStatus(MissionHud.Green, 1.4f);
            else if (prepared) hangarConsole.SetStatus(MissionHud.Amber, 1.8f, 2.5f);
            else hangarConsole.SetStatus(MissionHud.Red, 0.5f);
        }
        if (bulkheadLevers != null)
            foreach (var lever in bulkheadLevers)
            {
                if (lever == null) continue;
                if (!running) lever.SetStatus(MissionHud.Red, 0.4f);
                else if (s.bulkhead == 1) lever.SetStatus(MissionHud.Green, 1.6f);
                else if (s.bulkhead == 2) lever.SetStatus(MissionHud.Amber, 2.2f, 6f);
                else lever.SetStatus(MissionHud.Amber, 1.6f, 2f);
            }
        if (shipHatch != null)
        {
            if (s.hatchOpen) shipHatch.SetStatus(MissionHud.Green, 1.6f);
            else if (running) shipHatch.SetStatus(MissionHud.Amber, 1.8f, 2.5f);
            else shipHatch.SetStatus(MissionHud.Red, 0.4f);
        }
    }

    /// <summary>문 움직임 (상태만 보고 모든 화면에서 똑같이 움직인다)</summary>
    static void AnimateDoors(F2MissionDirector.LockdownDoor[] doors, bool open, float seconds)
    {
        if (doors == null) return;
        foreach (var d in doors)
        {
            if (d == null || d.leaf == null) continue;
            float target = open ? 1f : 0f;
            if (d.obstacle != null && d.obstacle.enabled == open) d.obstacle.enabled = !open;
            if (d.interactTrigger != null && d.interactTrigger.enabled == open) d.interactTrigger.enabled = !open;
            if (Mathf.Approximately(d.t, target)) continue;
            d.t = Mathf.MoveTowards(d.t, target, Time.deltaTime / seconds);
            d.leaf.position = d.closedPos + d.openOffset * Mathf.SmoothStep(0, 1, d.t);
            if (d.blocker != null) d.blocker.enabled = d.t < 0.6f;
        }
    }

    void AnimateHatch(bool open)
    {
        float target = open ? 1f : 0f;
        if (Mathf.Approximately(_hatchT, target)) return;
        _hatchT = Mathf.MoveTowards(_hatchT, target, Time.deltaTime / hatchSeconds);
        float k = Mathf.SmoothStep(0, 1, _hatchT);
        if (hatchLeafL != null && hatchLeafLOpen != null) hatchLeafL.position = Vector3.Lerp(_hatchLClosed, hatchLeafLOpen.position, k);
        if (hatchLeafR != null && hatchLeafROpen != null) hatchLeafR.position = Vector3.Lerp(_hatchRClosed, hatchLeafROpen.position, k);
    }

    void PlayAt(MissionInteractable device, AudioClip clip)
    {
        if (device != null && clip != null) GameAudio.PlayAt(clip, device.transform.position, 1f);
    }

    /// <summary>경보 사이렌: 관제실·격납고 문에서 alarmSeconds 동안 (각 화면)</summary>
    void Sirens()
    {
        if (Time.time >= _sirenUntil || Time.time < _nextSiren) return;
        _nextSiren = Time.time + SirenSeconds;
        PlayAt(hangarConsole, _sirenClip);
        if (hangarDoors != null) foreach (var d in hangarDoors) if (d != null && d.leaf != null) GameAudio.PlayAt(_sirenClip, d.closedPos, 1f);
    }

    /// <summary>우리 팀 누군가 이 물건을 들고 있는지 (목표 목록 표시용)</summary>
    static bool TeamHas(FarmingItemKind kind)
    {
        if (Stage2NetworkBootstrap.IsOnline)
        {
            foreach (var p in FpsNetworkPlayer.All) if (p != null && p.Inventory != null && p.Inventory.HasItem(kind)) return true;
            return false;
        }
        var me = LocalPlayer();
        var inventory = me != null ? me.GetComponent<FpsInventory>() : null;
        return inventory != null && inventory.HasItem(kind);
    }

    void AnnounceChanges(MissionState s)
    {
        if (_hud == null) return;
        if (!_shownInit) { _shownInit = true; _shown = s; if (Running(s)) _sirenUntil = 0f; return; }
        int mask = AllClampsMask;
        if (!_shown.fuelLinked && s.fuelLinked) { _hud.Toast("연료 라인 연결 완료"); PlayAt(fuelLine, _clankClip); }
        if (s.clamps != _shown.clamps)
        {
            if (AllClamps(s, mask)) _hud.Toast("고정 장치 2개 해제 완료");
            else if (s.clamps == 0) _hud.Toast("<color=#FCA5A5>시간 초과 · 고정 장치가 다시 잠겼습니다</color> 두 곳을 거의 동시에 풀어야 합니다");
            else _hud.Toast("고정 장치 한쪽 해제 · <color=#FCA5A5>" + (s.clampSeconds > 0 ? Mathf.RoundToInt(clampWindow) + "초 안에" : "이어서") + " 다른 쪽도 푸십시오!</color>");
            if (clamps != null)
                for (int i = 0; i < clamps.Length; i++)
                    if (((s.clamps ^ _shown.clamps) & (1 << i)) != 0) PlayAt(clamps[i], _clankClip);
        }
        if (!Prepared(_shown, mask) && Prepared(s, mask)) _hud.Toast("발사 준비 끝 · " + (TeamBatteries() > 0 ? "" : "<color=#FCA5A5>해치에 쓸 배터리 1개를 챙겨</color> ") + "<b>발사 관제실</b> 콘솔에서 발사 시퀀스를 시작하십시오");
        if (_shown.phase != s.phase)
        {
            if (Running(s))
            {
                _hud.Banner("발사 시퀀스 시작", "경보! 탈출선이 " + Clock(s.countdown) + " 뒤 출발합니다 · 격납 베이로 달리십시오", MissionHud.Red);
                _sirenUntil = Time.time + alarmSeconds; _nextSiren = 0f;
                PlayAt(hangarConsole, _alarmClip);
                _tLaunch = Time.time;
            }
            if (s.phase == (byte)Phase.Failed) _hud.Banner("임무 실패", "살아남은 대원이 없습니다", MissionHud.Red);
        }
        if (!_shown.hangarOpen && s.hangarOpen && hangarDoors != null && hangarDoors.Length > 0 && hangarDoors[0] != null)
            GameSounds.PlayAt(GameSound.HangarDoor, hangarDoors[0].closedPos);
        if (Running(s))
        {
            if (_shown.bulkhead == 0 && s.bulkhead != 0 && bulkheadDoors != null)
            {
                foreach (var d in bulkheadDoors) if (d != null && d.leaf != null) GameAudio.PlayAt(_clankClip, d.closedPos, 1f);
                if (_tBulkhead < 0f) _tBulkhead = Time.time;
            }
            if (_shown.bulkhead != 0 && s.bulkhead == 0 && bulkheadDoors != null)
                foreach (var d in bulkheadDoors) if (d != null && d.leaf != null) GameAudio.PlayAt(_clankClip, d.closedPos, 1f);
            if (!_shown.hatchOpen && s.hatchOpen)
            {
                _hud.Toast("탈출선 해치 열림 · <b>안으로 들어가십시오</b> (안은 안전합니다)");
                PlayAt(shipHatch, _clankClip);
                _tHatch = Time.time;
            }
            foreach (int mark in new[] { 60, 30, 10 })
                if (_shown.countdown > mark && s.countdown <= mark) _hud.Toast("<color=#FCA5A5>탈출선 출발까지 " + mark + "초</color>" + (s.hatchOpen ? "" : " · 해치에 배터리를 꽂아야 탈 수 있습니다"));
        }
        _shown = s;
    }

    /// <summary>탑승문이 달린 탈출선 전체 (EscapeShip_Discovery)</summary>
    Transform EscapeShip()
    {
        for (var t = hatchLeafL; t != null; t = t.parent)
            if (t.name.StartsWith("EscapeShip", StringComparison.Ordinal)) return t;
        return null;
    }

    /// <summary>탈출 장면(EscapeCutscene) → 결과 화면 (탄 대원 / 남겨진 대원) → 대기실로 돌아간다. 아무도 못 탔으면 바로 결과 화면</summary>
    void ShowEnding(string escapedText, string leftText, bool missed)
    {
        if (_endingShown) return;
        _endingShown = true;
        FpsHealth.DamageBlocked = true;
        var escaped = new List<string>(string.IsNullOrEmpty(escapedText) ? Array.Empty<string>() : escapedText.Split('\n'));
        var left = new List<string>(string.IsNullOrEmpty(leftText) ? Array.Empty<string>() : leftText.Split('\n'));
        var screen = FindFirstObjectByType<GameOverScreen>();
        if (missed)
        {
            if (screen != null) screen.ShowMissed("탈출선이 대원 없이 떠났습니다");
            else if (_hud != null) _hud.Banner("탈출 실패", "탈출선이 대원 없이 떠났습니다", MissionHud.Red);
        }
        else
        {
            EscapeCutscene.Play(EscapeShip(), shipHatch != null ? shipHatch.transform : null, boardZone, () =>
            {
                if (screen != null) screen.ShowEscape(escaped, left);
                else if (_hud != null) _hud.Banner("탈출 성공", "탈출선이 출발했습니다", MissionHud.Green);
            });
        }
    }

    // ================================================================== 목표 목록
    void UpdateHud(MissionState s)
    {
        if (_hud == null) return;
        int mask = AllClampsMask;
        _hud.BeginObjectives();
        if (s.phase == (byte)Phase.Prepare)
        {
            _hud.Line(s.fuelLinked, "연료 접속실에서 연료 라인 연결");
            string clampNote = AllClamps(s, mask) ? "" : s.clampSeconds > 0 ? "  <color=#FCA5A5>남은 시간 " + s.clampSeconds + "초</color>" : "  <color=#9FB3C2>(화물 적재실 · 지상 정비 구역, " + FloorMission.SyncHint(clampWindow) + ")</color>";
            _hud.Line(AllClamps(s, mask), "고정 장치 풀기  <b>" + Count(s.clamps) + " / " + ClampCount + "</b>" + clampNote);
            _hud.Line(TeamHas(FarmingItemKind.Battery), "탈출선 해치를 열 배터리 1개 챙기기  <color=#9FB3C2>(없으면 발사할 수 없습니다)</color>");
            if (Prepared(s, mask)) _hud.Line(false, "발사 관제실 콘솔에서 발사 시퀀스 시작  <color=#FCA5A5>(시작하면 " + Clock(Mathf.CeilToInt(launchSeconds)) + " 안에 탈출)</color>");
        }
        else if (Running(s))
        {
            string color = s.countdown <= 30 ? "#FCA5A5" : "#FCD34D";
            _hud.Raw("<color=" + color + ">▶</color> <b>탈출선 출발까지  <color=" + color + ">" + Clock(s.countdown) + "</color></b>");
            string bulk = s.bulkhead == 1 ? "  <color=#6EE7B7>열림</color>" : s.bulkhead == 2 ? "  <color=#FCD34D>닫히는 중 " + (s.bulkheadGrace / 10f).ToString("0.0") + "</color>" : "  <color=#9FB3C2>닫힘</color>";
            _hud.Line(false, "베이 복도 격벽 · 레버를 누르는 동안 열림" + bulk);
            _hud.Line(s.hatchOpen, "탈출선 해치에 배터리 1개 꽂기" + (s.hatchOpen || TeamHas(FarmingItemKind.Battery) ? "" : "  <color=#FCA5A5>(배터리 없음!)</color>"));
            _hud.Line(false, "탈출선 탑승  <b>" + s.boardIn + " / " + s.boardNeed + "명</b>  <color=#9FB3C2>(모두 타면 " + GameKeys.Label(GameAction.Interact) + " 키로 출발)</color>");
        }
        else if (s.phase == (byte)Phase.Escaped) _hud.Raw("<color=#6EE7B7>■ 탈출 성공</color>");
        else if (s.phase == (byte)Phase.Missed) _hud.Raw("<color=#FCA5A5>■ 탈출선이 떠났습니다</color>");
        else if (s.phase == (byte)Phase.Failed) _hud.Raw("<color=#FCA5A5>■ 임무 실패</color>");
        _hud.EndObjectives();
        int step = RadioStep(s);
        _hud.Radio(step, step >= 0 ? RadioLine(step) : null);
        _hud.Tick();
    }

    // ================================================================== 동료 무전 대사 (2층과 같은 방식: 지금 상태에 맞는 한 줄)
    int RadioStep(MissionState s)
    {
        if (Ended(s)) return -1;
        if (Running(s)) return s.hatchOpen ? 6 : 5;
        bool clampsDone = AllClamps(s, AllClampsMask);
        if (s.fuelLinked && clampsDone) return TeamHas(FarmingItemKind.Battery) ? 4 : 3;
        return s.fuelLinked ? 1 : clampsDone ? 2 : 0;
    }

    string RadioLine(int step)
    {
        bool solo = FloorMission.LivingPlayers() <= 1;
        switch (step)
        {
            case 0: return "드디어 격납고야. 위에서 보낸 전력 모듈과 항로 데이터는 탈출선에 들어와 있어. 연료 라인을 연결하고 고정 장치 2개를 풀자. 해치 전원은 끊겨 있으니 배터리 하나는 꼭 챙겨 둬.";
            case 1: return "연료 라인은 됐어. 이제 고정 장치야. 화물 적재실과 지상 정비 구역에 하나씩 있어. " + (solo ? "하나씩 차례로 풀면 돼." : "둘로 나뉘어서 신호를 맞추고 같이 풀자.");
            case 2: return "고정 장치는 다 풀렸어. 연료 접속실에서 연료 라인만 연결하면 돼.";
            case 3: return "준비는 끝났는데 배터리가 없어. 배터리 없이는 해치를 못 열어. 상자를 뒤져서 하나만 찾아보자.";
            case 4: return "준비 끝이야. 발사 관제실 콘솔을 켜면 경보가 울리고 놈들이 깨어나. 켜는 순간부터 탈출선까지 뛰어야 해. 준비됐어?";
            case 5: return "경보다, 뛰어! " + (solo ? "복도 격벽은 레버를 놓아도 잠깐 열려 있으니 그 사이에 지나가." : "복도 격벽은 한 명이 레버를 잡아 줘야 열려. 놓으면 곧 닫혀.") + " 탈출선 해치에는 배터리를 꽂아.";
            default: return "해치가 열렸어! 안으로 들어와, 안은 안전해. " + (solo ? "타면 바로 출발하자." : "다 타면 바로 출발하자.");
        }
    }

    static int Count(byte mask)
    {
        int n = 0;
        for (int m = mask; m != 0; m >>= 1) n += m & 1;
        return n;
    }

    /// <summary>판 기록 마지막 열 "임무 기록" (방장 화면 기준)</summary>
    void RecordProgress(MissionState s, int escaped, int left)
    {
        string Since(float t) => t >= 0f && _tLaunch >= 0f ? Mathf.RoundToInt(t - _tLaunch) + "초" : "-";
        PlayLog.MissionNote("매복 " + ((Ambush)s.ambush == Ambush.Stairs ? "계단" : (Ambush)s.ambush == Ambush.Hatch ? "해치" : "-") + " (" + _ambushReason + ")" +
            "; 격벽1 처음 열림 " + Since(_tBulkhead) + "; 해치 " + Since(_tHatch) + "; 출발 " + Since(Time.time) + " 남은 " + s.countdown + "초" +
            "; 탑승 " + escaped + " 남겨짐 " + left);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.5f);
        Gizmos.DrawWireCube(boardZone.center, boardZone.size);
    }
}
