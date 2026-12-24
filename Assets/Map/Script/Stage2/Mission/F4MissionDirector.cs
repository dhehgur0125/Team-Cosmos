using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using VoidLast.Monster;
using VoidLast.Player;

/// <summary>
/// 4층(동력 및 정비 구역) 임무 진행과 클리어 판정.
///
/// 클리어 조건
///  준비 (순서 없이 나눠서 할 수 있다)
///   · 정비 작업장(SE)에서 수리 공구를 챙긴다 (발전기가 고장 났을 때 필요).
///   · 전력 셀 보관실(NE)의 전력 셀 3개를 보조 발전기실(C)의 발전기에 끼운다.
///     전력 셀은 무거워서 한 대원이 하나만 들 수 있고, 드는 동안 달리기·사격을 할 수 없다 (FpsInventory, FpsInput).
///   · 냉각 설비실(SW)과 배관 구역(S)의 냉각 밸브 2개를 연다.
///  1. 발전기실 콘솔에서 발전기를 가동해 90초 돌린다. 발전기실을 비워도 계속 돌아간다 (2026-12-24 변경, 2층 연료 충전과 같음).
///     중간에 한 번 고장 나면 공구를 가진 대원이 발전기를 고쳐야 이어진다. 늦게 고치면 진행률이 조금씩 떨어진다 (2026-12-25). 가동하는 동안 일정한 간격으로 소음이 청각형 몬스터를 부른다 (GameBalance).
///  2. 배전실(NW)과 전력 제어실(N)의 스위치를 제한 시간(GameBalance.SyncWindow) 안에 둘 다 올린다 (늦으면 다시 내려감). 살아 있는 대원이 한 명뿐이면 시간 제한이 없다.
///     둘 다 올리면 전기가 돌아와 붉은 비상등이 흰 조명으로 바뀌고, 마지막에 올린 스위치에서 잠시 큰 소리가 나 몬스터가 몰려온다 (2026-12-25).
///  3. A 또는 B 계단 한 곳에 모두 모여 내려간다 (StairDoorController, FloorTransition, descentSides = "AB").
///  살아 있는 대원이 한 명도 없으면 임무 실패.
///
/// 멀티플레이: 판정은 방장(서버)만 하고 상태는 모든 대원에게 동기화된다. 오프라인(씬을 바로 실행)에서도 같은 규칙으로 진행한다.
/// 장치·물건·몬스터 배치는 메뉴 Tools/VOID LAST/Multiplayer/6e Build F4 Mission (F4MissionSetup).
/// </summary>
[DisallowMultipleComponent]
public sealed class F4MissionDirector : NetworkBehaviour, IFloorMission, IFloorMissionGoals
{
    public enum Phase : byte { Objectives = 0, Exit = 1, Failed = 2 }

    public struct MissionState : INetworkSerializable, IEquatable<MissionState>
    {
        public byte phase;
        public byte cells;             // 발전기에 끼운 전력 셀 수
        public byte valves;            // 연 냉각 밸브 (비트)
        public byte generator;         // 0 대기, 1 가동 중, 2 완료
        public float genProgress;      // 0~1
        public bool genPaused;         // 예전: 발전기실을 비워 멈춤 (2026-12-24부터 항상 false)
        public bool genBroken;         // 고장 (공구로 수리할 때까지 멈춤)
        public byte switches;          // 올린 스위치 (비트)
        public byte switchSeconds;     // 한쪽만 올렸을 때 남은 시간(초). 0 = 시간 제한 없음

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref phase);
            s.SerializeValue(ref cells);
            s.SerializeValue(ref valves);
            s.SerializeValue(ref generator);
            s.SerializeValue(ref genProgress);
            s.SerializeValue(ref genPaused);
            s.SerializeValue(ref genBroken);
            s.SerializeValue(ref switches);
            s.SerializeValue(ref switchSeconds);
        }

        public bool Equals(MissionState o) =>
            phase == o.phase && cells == o.cells && valves == o.valves && generator == o.generator && Mathf.Approximately(genProgress, o.genProgress) &&
            genPaused == o.genPaused && genBroken == o.genBroken && switches == o.switches && switchSeconds == o.switchSeconds;
    }

    [Header("장치")]
    [Tooltip("보조 발전기: 전력 셀을 끼우는 곳이자, 고장 나면 공구로 고치는 곳")]
    public MissionInteractable generator;
    public MissionInteractable generatorStart;
    [Tooltip("냉각 밸브 (MissionInteractable.index = 배열 순서)")]
    public MissionInteractable[] valves;
    [Tooltip("전력 스위치 (MissionInteractable.index = 배열 순서)")]
    public MissionInteractable[] switches;

    [Header("구역 (월드 좌표)")]
    [Tooltip("보조 발전기실 (캐비닛 배치 기준. 비워도 발전기는 돌아간다)")]
    public Bounds generatorRoom = new Bounds(new Vector3(7f, 26.2f, 5f), new Vector3(27f, 5f, 19f));
    [Tooltip("임무를 끝내면 켜지는 계단 입구 안내등 (A·B)")]
    public Light[] exitLights;

    [Header("규칙")]
    [Min(1)] public int cellsNeeded = 3;
    [Min(5f)] public float generatorSeconds = 90f;
    [Tooltip("가동이 이 비율 사이 어딘가에 이르면 한 번 고장 난다")]
    public Vector2 breakRange = new Vector2(0.35f, 0.65f);
    [Min(3f)] public float noiseInterval = 15f;
    [Tooltip("발전기 소음이 청각형 몬스터에게 들리는 반경(m)")]
    [Min(5f)] public float noiseRadius = 100f;
    [Tooltip("스위치 한쪽을 올린 뒤 다른 쪽을 올려야 하는 시간(초). 대원이 한 명뿐이면 적용하지 않는다")]
    [Min(1f)] public float switchWindow = 10f;
    [Tooltip("고장 난 뒤 이 시간(초)이 지나도록 고치지 않으면 진행률이 떨어지기 시작한다")]
    [Min(0f)] public float breakGraceSeconds = 20f;
    [Tooltip("고치지 않는 동안 1초에 떨어지는 진행률 (0.005 = 0.5%)")]
    [Min(0f)] public float breakLossPerSecond = 0.005f;
    [Tooltip("고장으로는 진행률이 이 아래로 떨어지지 않는다")]
    [Range(0f, 1f)] public float breakLossFloor = 0.2f;
    [Tooltip("전기가 돌아올 때 마지막 스위치에서 나는 큰 소리: 횟수(4초 간격)와 들리는 반경(m)")]
    [Min(0)] public int surgePulses = 3;
    [Min(5f)] public float surgeNoiseRadius = 80f;
    [Tooltip("불이 켜진 뒤 큰 소리가 나기까지(초). 스위치를 올린 대원이 가까운 캐비닛(약 10m)에 숨거나 빠져나갈 시간")]
    [Min(0f)] public float surgeDelaySeconds = 4f;

    [Header("UI")]
    public TMP_FontAsset font;

    public static F4MissionDirector Instance { get; private set; }

    readonly NetworkVariable<MissionState> _net = new NetworkVariable<MissionState>();
    readonly List<FpsHealth> _players = new List<FpsHealth>();
    MissionState _offline, _shown;
    bool _shownInit, _brokeOnce, _lossTold;
    int _lastSwitch, _surgeLeft;
    float _genAccum, _breakAt, _brokenAt, _nextSurge, _nextNoise, _switchTimer, _cooldown, _hold;
    string _lastVisualKey;
    MissionHud _hud;
    AudioClip _clankClip, _alarmClip, _sirenClip;
    const float SurgeSeconds = 4f;   // 사이렌 한 번 길이 = 소리 간격

    public MissionState State => IsSpawned ? _net.Value : _offline;
    /// <summary>판정을 맡는 쪽인지 (방장 또는 오프라인)</summary>
    bool Judges => !IsSpawned || IsServer;
    int ValveMask => (1 << (valves != null ? valves.Length : 0)) - 1;
    int SwitchMask => (1 << (switches != null ? switches.Length : 0)) - 1;
    static bool All(byte value, int mask) => mask != 0 && (value & mask) == mask;
    bool Fueled(MissionState s) => s.cells >= cellsNeeded && All(s.valves, ValveMask);

    public bool ExitUnlocked => State.phase == (byte)Phase.Exit;

    /// <summary>스캐너 길 안내: 지금 쓸 수 있는 장치, 없으면 필요한 물건(전력 셀·공구) 또는 다음에 올릴 스위치</summary>
    public void CollectGoals(FpsHealth me, List<MissionGoal> goals)
    {
        var s = State;
        if (s.phase != (byte)Phase.Objectives) return;
        foreach (var d in FindObjectsByType<MissionInteractable>(FindObjectsSortMode.None))
            if (d != null && d.isActiveAndEnabled && d.gameObject.scene == gameObject.scene && Available(d, s, me, out var label, out _))
                goals.Add(new MissionGoal { target = d.transform, label = label });
        void NeedItem(FarmingItemKind kind, string label) { if (FloorMission.AddPickups(this, goals, kind, label) == 0) FloorMission.AddCarriers(me, goals, kind, label); }
        // 전력 셀과 냉각 밸브는 순서가 없다 → 밸브가 남아 있어도 셀이 모자라면 셀도 가리킨다 (화면에는 가까운 것 몇 개만)
        var inv = me != null ? me.GetComponent<FpsInventory>() : null;
        if (goals.Count > 0)
        {
            if (s.generator == 0 && !s.genBroken && s.cells < cellsNeeded && (inv == null || !inv.HasItem(FarmingItemKind.PowerCell)))
                FloorMission.AddPickups(this, goals, FarmingItemKind.PowerCell, "전력 셀 줍기 (" + s.cells + "/" + cellsNeeded + ")");
            return;
        }
        if (s.genBroken) NeedItem(FarmingItemKind.ToolKit, "공구 줍기 (발전기 수리)");
        else if (s.generator == 0 && s.cells < cellsNeeded) NeedItem(FarmingItemKind.PowerCell, "전력 셀 줍기 (" + s.cells + "/" + cellsNeeded + ")");
        else if (s.generator == 1)
        {
            // 지킬 필요가 없다: 고장에 대비할 공구, 있으면 다음에 올릴 스위치
            if (!TeamHas(FarmingItemKind.ToolKit)) NeedItem(FarmingItemKind.ToolKit, "공구 줍기 (고장 대비)");
            else FloorMission.AddDevices(this, goals, d => d.kind == MissionInteractable.Kind.PowerSwitch, "전력 스위치 (다음 할 일)");
        }
    }
    public bool IsInLockedArea(Vector3 point) => false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    void Awake()
    {
        Instance = this;
        // 밸런스 설정: 발전기 시간 × 인원 배율, 소음 반경·간격, 스위치 시간 제한 (GameBalance)
        generatorSeconds *= GameBalance.HoldoutScale;
        noiseRadius = GameBalance.Current.holdoutNoiseRadius;
        switchWindow = GameBalance.SyncWindow;
        FloorMission.Register(this);
        _clankClip = F2MissionDirector.MakeClank();
        _alarmClip = F2MissionDirector.MakeAlarm();
        _sirenClip = F3MissionDirector.MakeSiren();
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        FloorMission.Unregister(this);
        base.OnDestroy();
    }

    void Start()
    {
        _hud = new MissionHud(transform, font, "4층 · 동력 및 정비 구역");
        ApplyVisuals(State, true);
    }

    public override void OnNetworkSpawn()
    {
    }

    public override void OnNetworkDespawn()
    {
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
        ApplyVisuals(s, false);
        AnnounceChanges(s);
        GeneratorHum(s);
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
            if (s.generator == 1)
            {
                // 발전기실에 대원이 없어도 돌아간다 (2026-12-24 변경). 고장만 멈춘다
                s.genPaused = false;
                if (_genAccum < s.genProgress) _genAccum = s.genProgress;   // 방장이 바뀌는 등으로 값이 어긋났을 때 보정
                // 가동 중간에 한 번 고장 난다: 공구로 고칠 때까지 멈춘다
                if (!_brokeOnce && _genAccum >= _breakAt) { _brokeOnce = true; s.genBroken = true; _brokenAt = Time.time; }
                if (!s.genBroken) _genAccum = Mathf.Min(1f, _genAccum + dt / generatorSeconds);
                else if (Time.time - _brokenAt > breakGraceSeconds && _genAccum > breakLossFloor)
                    _genAccum = Mathf.Max(breakLossFloor, _genAccum - breakLossPerSecond * dt);
                s.genProgress = _genAccum >= 1f ? 1f : Mathf.Floor(_genAccum * 200f) / 200f;   // 화면/네트워크용 값은 0.5% 단위
                if (Time.time >= _nextNoise) { _nextNoise = Time.time + GameBalance.NextHoldoutNoise((1f - _genAccum) * generatorSeconds); MissionNoise(generatorStart); }
                if (_genAccum >= 1f) { s.generator = 2; s.genPaused = false; }
            }

            // 스위치: 한쪽만 올린 상태로 시간이 지나면 다시 내려간다 (대원이 한 명뿐이면 시간 제한 없음)
            int mask = SwitchMask;
            if (s.switches != 0 && !All(s.switches, mask))
            {
                if (alive >= 2)
                {
                    _switchTimer -= dt;
                    if (_switchTimer <= 0f) { s.switches = 0; s.switchSeconds = 0; }
                    else s.switchSeconds = (byte)Mathf.Clamp(Mathf.CeilToInt(_switchTimer), 1, 255);
                }
                else { _switchTimer = switchWindow; s.switchSeconds = 0; }
            }
            else s.switchSeconds = 0;

            if (s.generator == 2 && All(s.switches, mask)) { s.phase = (byte)Phase.Exit; _surgeLeft = surgePulses; _nextSurge = Time.time + surgeDelaySeconds; }
        }
        if (_surgeLeft > 0 && Time.time >= _nextSurge)
        {
            // 전기가 돌아온 소리: 마지막 스위치로 몬스터를 부른다 (눈 있는 몬스터는 소리를 듣지 않으므로 위치를 알려 준다). 대원을 따라가지는 않는다
            _surgeLeft--; _nextSurge = Time.time + SurgeSeconds;
            Vector3 at = switches[_lastSwitch].transform.position;
            GunNoise.Emit(at, surgeNoiseRadius);
            foreach (var eyed in FindObjectsByType<EyedMonsterAI>(FindObjectsSortMode.None)) eyed.Alert(at);
        }
        SetState(s);
    }

    /// <summary>현재 청각형 몬스터에게 임무 소음을 전달한다. 발전기 자리는 몬스터가 걸어서 닿을 수 없어 콘솔에서 낸다.</summary>
    void MissionNoise(MissionInteractable source)
    {
        if (source == null) return;
        GunNoise.Emit(source.transform.position, noiseRadius);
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
            case MissionInteractable.Kind.Generator: return generator;
            case MissionInteractable.Kind.GeneratorStart: return generatorStart;
            case MissionInteractable.Kind.CoolantValve: return valves != null && index >= 0 && index < valves.Length ? valves[index] : null;
            case MissionInteractable.Kind.PowerSwitch: return switches != null && index >= 0 && index < switches.Length ? switches[index] : null;
            default: return null;
        }
    }

    void TryApply(MissionInteractable.Kind kind, int index, Vector3 from, bool checkDistance, FpsInventory inventory, ulong clientId)
    {
        var device = Device(kind, index);
        if (device == null) return;
        if (checkDistance)
        {
            var box = device.GetComponent<Collider>();
            Vector3 point = box != null ? box.ClosestPoint(from) : device.transform.position;
            if (Vector3.Distance(from, point) > device.maxDistance + 2.5f) return;
        }
        var s = State;
        if (s.phase != (byte)Phase.Objectives) return;
        bool usedCell = false;
        switch (kind)
        {
            case MissionInteractable.Kind.Generator:
                if (s.genBroken)
                {
                    // 고장 수리: 공구가 있어야 한다 (공구는 사라지지 않는다)
                    if (inventory == null || !inventory.HasItem(FarmingItemKind.ToolKit)) return;
                    s.genBroken = false;
                }
                else
                {
                    if (s.cells >= cellsNeeded || inventory == null || !inventory.HasItem(FarmingItemKind.PowerCell)) return;
                    s.cells++;
                    usedCell = true;
                }
                break;
            case MissionInteractable.Kind.CoolantValve:
                if ((s.valves & (1 << index)) != 0) return;
                s.valves |= (byte)(1 << index);
                break;
            case MissionInteractable.Kind.GeneratorStart:
                if (s.generator != 0 || !Fueled(s)) return;
                s.generator = 1; s.genProgress = 0f; s.genPaused = false; s.genBroken = false; _genAccum = 0f; _brokeOnce = false;
                _breakAt = UnityEngine.Random.Range(breakRange.x, breakRange.y);
                _nextNoise = Time.time + GameBalance.NextHoldoutNoise(generatorSeconds);
                MissionNoise(generatorStart);
                break;
            case MissionInteractable.Kind.PowerSwitch:
                if (s.generator != 2 || (s.switches & (1 << index)) != 0) return;
                if (s.switches == 0) _switchTimer = switchWindow;   // 첫 번째를 올린 순간부터 시간을 잰다
                s.switches |= (byte)(1 << index);
                _lastSwitch = index;
                break;
            default:
                return;
        }
        SetState(s);
        if (usedCell) ConsumeItem(inventory, FarmingItemKind.PowerCell, clientId);
    }

    /// <summary>장치에 쓴 임무 물건을 그 대원의 인벤토리에서 없앤다 (인벤토리는 대원 본인 화면이 관리한다)</summary>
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

    // ================================================================== 내 화면: F 길게 누르기
    static FpsHealth LocalPlayer()
    {
        if (Stage2NetworkBootstrap.IsOnline) return FpsNetworkPlayer.Local != null ? FpsNetworkPlayer.Local.Health : null;
        var cam = Camera.main;
        return cam != null ? cam.GetComponentInParent<FpsHealth>() : null;
    }

    const string Need = "<color=#FCA5A5>";

    /// <summary>지금 이 장치를 쓸 수 있는지. 쓸 수 있으면 label에 할 일, 못 쓰면 reason에 이유(화면 안내)</summary>
    bool Available(MissionInteractable d, MissionState s, FpsHealth me, out string label, out string reason)
    {
        reason = null; label = d.actionLabel;
        var inventory = me != null ? me.GetComponent<FpsInventory>() : null;
        bool Has(FarmingItemKind k) => inventory != null && inventory.HasItem(k);
        bool objectives = s.phase == (byte)Phase.Objectives;
        switch (d.kind)
        {
            case MissionInteractable.Kind.Generator:
                if (s.genBroken)
                {
                    if (!Has(FarmingItemKind.ToolKit)) { reason = Need + "발전기 고장!</color> 수리 공구가 필요합니다 · 정비 작업장에 있습니다"; return false; }
                    label = "공구로 발전기 수리";
                    return objectives;
                }
                if (s.generator == 1) { reason = "발전기 가동 중  " + Mathf.RoundToInt(s.genProgress * 100) + "%"; return false; }
                if (s.generator == 2) { reason = "발전기 가동 완료"; return false; }
                if (s.cells >= cellsNeeded) { reason = "전력 셀 " + cellsNeeded + "개 장착 완료 · 콘솔에서 가동하십시오"; return false; }
                if (!Has(FarmingItemKind.PowerCell)) { reason = Need + "전력 셀이 필요합니다</color>  (" + s.cells + " / " + cellsNeeded + ") · 전력 셀 보관실에 있습니다"; return false; }
                label = "전력 셀 끼우기";
                return objectives;
            case MissionInteractable.Kind.CoolantValve:
                if ((s.valves & (1 << d.index)) != 0) { reason = "냉각 밸브 열림"; return false; }
                return objectives;
            case MissionInteractable.Kind.GeneratorStart:
                if (s.generator == 1) { reason = "발전기 가동 중  " + Mathf.RoundToInt(s.genProgress * 100) + "%"; return false; }
                if (s.generator == 2) { reason = "발전기 가동 완료 · 배전실과 전력 제어실의 스위치를 올리십시오"; return false; }
                if (s.cells < cellsNeeded) { reason = Need + "전력 셀이 모자랍니다</color>  (" + s.cells + " / " + cellsNeeded + ")"; return false; }
                if (!All(s.valves, ValveMask)) { reason = Need + "냉각 밸브를 먼저 여십시오</color> · 냉각 설비실과 배관 구역"; return false; }
                return objectives;
            case MissionInteractable.Kind.PowerSwitch:
                if ((s.switches & (1 << d.index)) != 0) { reason = All(s.switches, SwitchMask) ? "전력 연결 완료" : "스위치 올림 · " + (s.switchSeconds > 0 ? "<b>" + s.switchSeconds + "초</b> 안에 다른 쪽도 올려야 합니다" : "다른 쪽도 올려야 합니다"); return false; }
                if (s.generator != 2) { reason = Need + "전력이 없습니다</color> · 먼저 보조 발전기를 가동하십시오"; return false; }
                return objectives;
        }
        reason = "";
        return false;
    }

    void LocalInteraction(MissionState s)
    {
        MissionInteractable target = null;
        string prompt = "";
        float progress = 0f;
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

        if (target == null) _hold = 0f;
        else if (!Available(target, s, me, out var label, out var reason)) { _hold = 0f; prompt = reason ?? ""; }
        else
        {
            if (GameKeys.Held(GameAction.Interact) && _cooldown <= 0f)
            {
                _hold += Time.deltaTime;
                if (_hold >= target.holdSeconds) { _hold = 0f; _cooldown = 0.6f; Request(target, me); }
            }
            else _hold = 0f;
            progress = _hold / target.holdSeconds;
            prompt = "[" + GameKeys.Label(GameAction.Interact) + "] 길게 눌러 " + label;
        }
        if (_hud != null) _hud.SetPrompt(prompt, progress);
    }

    // ================================================================== 장치 표시등 / 알림
    void ApplyVisuals(MissionState s, bool force)
    {
        string key = s.cells + "|" + s.valves + "|" + s.generator + "|" + s.genPaused + "|" + s.genBroken + "|" + s.switches + "|" + s.phase;
        if (!force && key == _lastVisualKey) return;
        _lastVisualKey = key;
        bool halted = s.genPaused || s.genBroken;
        if (generator != null)
        {
            if (s.generator == 2) generator.SetStatus(MissionHud.Green, 1.6f);
            else if (s.generator == 1) generator.SetStatus(halted ? MissionHud.Red : MissionHud.Amber, 2.4f, halted ? 6f : 3.5f);
            else if (s.cells >= cellsNeeded) generator.SetStatus(MissionHud.Green, 1f);
            else generator.SetStatus(MissionHud.Amber, 1.4f, 2f);
        }
        if (generatorStart != null)
        {
            if (s.generator == 2) generatorStart.SetStatus(MissionHud.Green, 1.4f);
            else if (s.generator == 1) generatorStart.SetStatus(halted ? MissionHud.Red : MissionHud.Amber, 2f, halted ? 6f : 3.5f);
            else if (Fueled(s)) generatorStart.SetStatus(MissionHud.Amber, 1.8f, 2.5f);
            else generatorStart.SetStatus(MissionHud.Red, 0.5f);
        }
        if (valves != null)
            for (int i = 0; i < valves.Length; i++)
            {
                if (valves[i] == null) continue;
                if ((s.valves & (1 << i)) != 0) valves[i].SetStatus(MissionHud.Green, 1.2f); else valves[i].SetStatus(MissionHud.Amber, 1.6f, 2f);
            }
        if (switches != null)
            for (int i = 0; i < switches.Length; i++)
            {
                if (switches[i] == null) continue;
                if (All(s.switches, SwitchMask)) switches[i].SetStatus(MissionHud.Green, 1.4f);
                else if ((s.switches & (1 << i)) != 0) switches[i].SetStatus(MissionHud.Amber, 2.2f, 6f);
                else if (s.generator == 2) switches[i].SetStatus(MissionHud.Amber, 1.8f, 2.5f);
                else switches[i].SetStatus(MissionHud.Red, 0.5f);
            }
        if (exitLights != null)
            foreach (var l in exitLights)
            {
                if (l == null) continue;
                l.enabled = s.phase == (byte)Phase.Exit;
                l.color = MissionHud.Amber;
            }
        if (s.phase == (byte)Phase.Exit && !_lit) RestoreLights(force);
    }

    bool _lit;
    /// <summary>전기가 돌아온 연출: 이 층의 붉은 비상등이 잠깐 꺼졌다가 발전기에서 가까운 곳부터 흰 조명으로 켜진다. 고장 난 등(Broken)은 계속 깜빡인다</summary>
    void RestoreLights(bool instant)
    {
        _lit = true;
        var lights = GameObject.Find("VOID_LAST_Ship/F4_Power/Lights");
        if (lights == null) return;
        Vector3 from = generatorRoom.center;
        foreach (var lamp in lights.GetComponentsInChildren<EmergencyLightFlicker>())
            lamp.RestorePower(new Color(0.8f, 0.9f, 1f), 1.5f, instant ? 0f : 1.2f + Vector3.Distance(from, lamp.transform.position) / 25f);
    }

    void PlayAt(MissionInteractable device, AudioClip clip)
    {
        if (device != null && clip != null) GameAudio.PlayAt(clip, device.transform.position, 1f);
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

    GameSoundLoop _hum;
    /// <summary>발전기가 돌아가는 동안 웅웅거리는 소리 (고장 나면 멈춤)</summary>
    void GeneratorHum(MissionState s)
    {
        bool on = s.generator != 0 && !s.genBroken;
        if (on && _hum == null && generator != null) { _hum = GameSounds.Loop(GameSound.Generator, generator.transform); _hum.FadeSeconds = 2.5f; }
        if (_hum != null) _hum.On = on;
    }

    void AnnounceChanges(MissionState s)
    {
        if (_hud == null) return;
        if (!_shownInit) { _shownInit = true; _shown = s; return; }
        if (s.cells > _shown.cells) { _hud.Toast("전력 셀 장착  " + s.cells + " / " + cellsNeeded); PlayAt(generator, _clankClip); }
        if (s.valves != _shown.valves)
        {
            _hud.Toast("냉각 밸브 열림  " + Count(s.valves) + " / " + (valves != null ? valves.Length : 0));
            if (valves != null) for (int i = 0; i < valves.Length; i++) if (((s.valves ^ _shown.valves) & (1 << i)) != 0) PlayAt(valves[i], _clankClip);
        }
        if (_shown.generator == 0 && s.generator == 1 && generator != null) GameSounds.PlayAt(GameSound.PowerOn, generator.transform.position);
        if (!_shown.genBroken && s.genBroken && generator != null) GameSounds.PlayAt(GameSound.PowerDown, generator.transform.position);
        if (_shown.generator == 0 && s.generator == 1) _hud.Toast("발전기 가동 · <color=#FCA5A5>소음이 퍼집니다!</color> 방을 비워도 계속 돌아갑니다 · 고장 나면 공구로 고치십시오");
        if (!_shown.genBroken && s.genBroken) { _lossTold = false; _hud.Toast("<color=#FCA5A5>발전기 고장!</color> 공구로 빨리 고치십시오 · 늦으면 진행률이 떨어집니다"); PlayAt(generator, _alarmClip); }
        if (s.genBroken && !_lossTold && s.genProgress < _shown.genProgress) { _lossTold = true; _hud.Toast("<color=#FCA5A5>발전기 진행률이 떨어지고 있습니다!</color> 서둘러 공구로 고치십시오"); PlayAt(generator, _alarmClip); }
        if (_shown.genBroken && !s.genBroken && s.generator == 1) { _hud.Toast("발전기 수리 완료 · 가동을 이어 갑니다"); PlayAt(generator, _clankClip); }
        if (_shown.generator == 1 && s.generator == 2) _hud.Toast("발전기 가동 완료 · <b>배전실</b>과 <b>전력 제어실</b>의 스위치를 올리십시오");
        if (s.switches != _shown.switches)
        {
            if (All(s.switches, SwitchMask)) { }   // 아래 Exit 알림으로 대신한다
            else if (s.switches == 0) _hud.Toast("<color=#FCA5A5>시간 초과 · 스위치가 다시 내려갔습니다</color> 두 곳을 거의 동시에 올려야 합니다");
            else _hud.Toast("스위치 한쪽 올림 · <color=#FCA5A5>" + (s.switchSeconds > 0 ? Mathf.RoundToInt(switchWindow) + "초 안에" : "이어서") + " 다른 쪽도 올리십시오!</color>");
            if (switches != null) for (int i = 0; i < switches.Length; i++) if (((s.switches ^ _shown.switches) & (1 << i)) != 0) PlayAt(switches[i], _clankClip);
        }
        if (_shown.phase != s.phase)
        {
            if (s.phase == (byte)Phase.Exit)
            {
                _hud.Banner("전력 복구", "곧 큰 소리가 나고 몬스터가 스위치 쪽으로 몰려옵니다 · 피하거나 숨으십시오", MissionHud.Red);
                _hud.Toast("<b>A 또는 B 계단 한 곳에 모두 모여 3층으로 내려가십시오</b> (계단 반쯤에서 " + GameKeys.Label(GameAction.Interact) + ")");
                for (int i = 0; i < switches.Length; i++) if (((s.switches ^ _shown.switches) & (1 << i)) != 0) _lastSwitch = i;
                GameSounds.Play2D(GameSound.PowerOn);
                StartCoroutine(SurgeSiren());
            }
            if (s.phase == (byte)Phase.Failed) _hud.Banner("임무 실패", "살아남은 대원이 없습니다", MissionHud.Red);
        }
        _shown = s;
    }

    System.Collections.IEnumerator SurgeSiren()
    {
        yield return new WaitForSeconds(surgeDelaySeconds);
        for (int i = 0; i < surgePulses; i++) { PlayAt(switches[_lastSwitch], _sirenClip); yield return new WaitForSeconds(SurgeSeconds); }
    }

    // ================================================================== 목표 목록
    void UpdateHud(MissionState s)
    {
        if (_hud == null) return;
        int valveCount = valves != null ? valves.Length : 0, switchCount = switches != null ? switches.Length : 0;
        _hud.BeginObjectives();
        _hud.Line(s.cells >= cellsNeeded, "전력 셀을 보조 발전기에 끼우기  <b>" + s.cells + " / " + cellsNeeded + "</b>" + (s.cells >= cellsNeeded ? "" : "  <color=#9FB3C2>(한 번에 1개, 드는 동안 달리기·사격 불가)</color>"));
        _hud.Line(All(s.valves, ValveMask), "냉각 밸브 열기  <b>" + Count(s.valves) + " / " + valveCount + "</b>" + (All(s.valves, ValveMask) ? "" : "  <color=#9FB3C2>(냉각 설비실 · 배관 구역)</color>"));
        if (s.generator != 2) _hud.Line(TeamHas(FarmingItemKind.ToolKit), "정비 작업장에서 수리 공구 챙기기");
        if (Fueled(s))
        {
            if (s.generator == 0) _hud.Line(false, "발전기실 콘솔에서 발전기 가동");
            else if (s.generator == 1)
            {
                string note = s.genBroken ? "  <color=#FCA5A5>고장 · 늦게 고치면 떨어집니다</color>"
                    : "  <color=#FCA5A5>소음 주의</color>";
                _hud.Line(false, "발전기 가동 중  <b>" + Mathf.RoundToInt(s.genProgress * 100) + "%</b>" + note);
            }
            else _hud.Line(true, "발전기 가동 완료");
        }
        if (s.generator == 2)
        {
            string note = All(s.switches, SwitchMask) ? "" : s.switchSeconds > 0 ? "  <color=#FCA5A5>남은 시간 " + s.switchSeconds + "초</color>" : "  <color=#9FB3C2>(배전실 · 전력 제어실, " + FloorMission.SyncHint(switchWindow) + ")</color>";
            _hud.Line(All(s.switches, SwitchMask), "전력 스위치 올리기  <b>" + Count(s.switches) + " / " + switchCount + "</b>" + note);
        }
        if (s.phase == (byte)Phase.Exit) _hud.Raw("<color=#FCD34D>▶</color> <b>A 또는 B 계단에 모여 3층으로 내려가기</b>");
        else if (s.phase == (byte)Phase.Failed) _hud.Raw("<color=#FCA5A5>■ 임무 실패</color>");
        _hud.EndObjectives();
        int step = RadioStep(s);
        _hud.Radio(step, step >= 0 ? RadioLine(step) : null);
        _hud.Tick();
    }

    // ================================================================== 동료 무전 대사 (2층과 같은 방식: 지금 상태에 맞는 한 줄)
    int RadioStep(MissionState s)
    {
        if (s.phase == (byte)Phase.Failed) return -1;
        if (s.phase == (byte)Phase.Exit) return 9;
        if (s.generator == 2) return 8;
        bool tool = TeamHas(FarmingItemKind.ToolKit);
        if (s.generator == 1) return !s.genBroken ? 5 : tool ? 6 : 7;
        if (Fueled(s)) return tool ? 4 : 3;
        return s.cells >= cellsNeeded ? 1 : All(s.valves, ValveMask) ? 2 : 0;
    }

    string RadioLine(int step)
    {
        bool solo = FloorMission.LivingPlayers() <= 1;
        switch (step)
        {
            case 0: return "여긴 동력 구역이야. 전기가 끊겨서 아래로 가는 길이 막혔어. 전력 셀 3개를 보조 발전기실로 옮기고 냉각 밸브 2개를 열자. 셀은 무거워서 한 번에 하나씩만 들 수 있어.";
            case 1: return "셀은 다 끼웠어. 냉각 밸브가 남았어. 냉각 설비실과 배관 구역을 확인하자.";
            case 2: return "냉각 밸브는 다 열었어. 이제 전력 셀이야. 전력 셀 보관실에서 발전기실까지 옮기자.";
            case 3: return "이제 발전기를 켤 수 있어. 그런데 낡아서 돌다가 멈출지도 몰라. 멈춘 채로 두면 출력이 떨어지니까, 켜기 전에 정비 작업장에서 수리 공구를 챙겨 두자.";
            case 4: return "공구도 있으니 준비 끝이야. 발전기실 콘솔에서 발전기를 켜자. 소리가 꽤 클 거야.";
            case 5: return "발전기가 돌아간다! 자리를 비워도 계속 돌아가. 소리를 듣고 놈들이 올 테니 조심하고, 중간에 멈추면 공구로 고치자.";
            case 6: return "발전기가 멈췄어! 오래 두면 출력이 떨어져. 공구를 가진 사람이 빨리 가서 고치자.";
            case 7: return "발전기가 멈췄어! 고치려면 공구가 필요해. 정비 작업장에 있을 거야. 오래 두면 출력이 떨어지니까 서두르자.";
            case 8: return "발전기가 다 돌았어. 이제 배전실과 전력 제어실의 스위치를 올리자. 전기가 돌아오면 큰 소리가 날 테니 도망갈 길부터 봐 둬. " + (solo ? "하나씩 차례로 올려." : "둘로 나뉘어서 신호를 맞추고 같이 올리자.");
            default: return "불이 들어왔어! 그런데 곧 큰 소리가 날 거야. 놈들이 스위치 쪽으로 몰려올 테니 어서 피하거나 숨자. A든 B든 한 계단에 다 같이 모이자. 아래는 중앙 통제 구역이야. 거기서 탈출선에 넣을 항로 데이터를 구해야 해.";
        }
    }

    static int Count(byte mask)
    {
        int n = 0;
        for (int m = mask; m != 0; m >>= 1) n += m & 1;
        return n;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.5f);
        Gizmos.DrawWireCube(generatorRoom.center, generatorRoom.size);
    }
}
