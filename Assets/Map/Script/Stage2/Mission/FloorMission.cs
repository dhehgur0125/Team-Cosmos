using UnityEngine;

/// <summary>
/// 층 임무 공통 창구. 그 층의 임무 진행자(F2MissionDirector, F3MissionDirector)가 켜질 때 등록한다.
/// 층 이동(FloorTransition)과 고치(CocoonSystem)는 어느 층 임무인지 몰라도 이것만 보면 된다.
/// 임무가 없는 층은 Current가 비어 있다 (계단이 바로 열림).
/// </summary>
public interface IFloorMission
{
    /// <summary>클리어 조건을 채워서 아래층으로 내려갈 수 있는지</summary>
    bool ExitUnlocked { get; }
    /// <summary>아직 잠겨 있어 들어갈 수 없는 곳인지 (고치가 생기면 안 되는 곳)</summary>
    bool IsInLockedArea(Vector3 point);
}

/// <summary>스캐너 길 안내에 쓰는 '지금 할 일' 위치 하나 (장치·물건·계단)</summary>
public struct MissionGoal
{
    public Transform target;   // 따라 움직이는 대상 (없으면 point)
    public Vector3 point;
    public string label;
    public Vector3 Position => target != null ? target.position : point;
}

/// <summary>
/// 층 임무가 '지금 할 일' 위치를 알려 준다 (스캐너로 스캔하면 거리와 상관없이 그쪽에 화살표, ItemDetector).
/// 임무를 다 했거나 임무가 없는 층은 FloorMission.CollectGoals가 내려갈 수 있는 계단을 넣는다.
/// </summary>
public interface IFloorMissionGoals
{
    /// <summary>내(me) 입장에서 지금 할 일 위치를 goals에 넣는다. 넣은 것이 없으면 계단 안내로 넘어간다</summary>
    void CollectGoals(VoidLast.Player.FpsHealth me, System.Collections.Generic.List<MissionGoal> goals);
}

public static class FloorMission
{
    /// <summary>
    /// 지금 할 일 위치 (스캐너 길 안내). 층 임무가 알려 주는 것이 먼저, 없으면(임무 끝·임무 없는 층) 내려갈 수 있는 계단.
    /// </summary>
    public static void CollectGoals(VoidLast.Player.FpsHealth me, System.Collections.Generic.List<MissionGoal> goals)
    {
        goals.Clear();
        var mission = Current;
        if (mission != null && !mission.ExitUnlocked && mission is IFloorMissionGoals g) g.CollectGoals(me, goals);
        if (goals.Count > 0) return;
        var ft = FloorTransition.Instance;
        if (ft == null || ft.floor <= 1 || !ft.CanDescend) return;
        foreach (char side in new[] { 'A', 'B' })
        {
            if (!ft.AllowsSide(side)) continue;
            float s = side == 'A' ? -1f : 1f;
            goals.Add(new MissionGoal { point = new Vector3(s * 42f, ft.FloorY + 1.2f, 0f), label = side + " 계단 (아래층으로)" });
        }
    }

    /// <summary>도우미: 씬에 있는 이 종류의 장치 (번호 무시) 중 조건에 맞는 것을 목표로 넣는다</summary>
    public static void AddDevices(Component owner, System.Collections.Generic.List<MissionGoal> goals, System.Func<MissionInteractable, bool> wanted, string label = null)
    {
        foreach (var d in Object.FindObjectsByType<MissionInteractable>(FindObjectsSortMode.None))
            if (d != null && d.isActiveAndEnabled && d.gameObject.scene == owner.gameObject.scene && wanted(d))
                goals.Add(new MissionGoal { target = d.transform, label = label ?? d.actionLabel });
    }

    /// <summary>도우미: 아직 아무도 안 주운 이 물건(바닥·상자 속)을 목표로 넣는다. 넣은 수</summary>
    public static int AddPickups(Component owner, System.Collections.Generic.List<MissionGoal> goals, VoidLast.Player.FarmingItemKind kind, string label)
    {
        int n = 0;
        VoidLast.Player.LootContainer[] boxes = null;
        foreach (var p in Object.FindObjectsByType<VoidLast.Player.FpsWorldPickup>(FindObjectsSortMode.None))
        {
            if (p == null || !p.isActiveAndEnabled || p.IsClaimed || p.Item != kind || p.gameObject.scene != owner.gameObject.scene) continue;
            Transform at = p.transform;
            if (p.storedInContainer)
            {
                // 상자 속 물건은 물건 자리가 아니라 실제로 들어 있는 상자를 가리킨다 (무작위 배터리는 물건 자리가 상자와 멀리 떨어져 있음)
                boxes ??= Object.FindObjectsByType<VoidLast.Player.LootContainer>(FindObjectsSortMode.None);
                at = null;
                foreach (var b in boxes) if (b.gameObject.scene == owner.gameObject.scene && b.Holds(p)) { at = b.transform; break; }
                if (at == null) continue;
            }
            goals.Add(new MissionGoal { target = at, label = label + (p.storedInContainer ? " (상자 안)" : "") });
            n++;
        }
        return n;
    }

    /// <summary>도우미: 이 물건을 든 다른 대원 쪽 (주울 물건이 없을 때)</summary>
    public static void AddCarriers(VoidLast.Player.FpsHealth me, System.Collections.Generic.List<MissionGoal> goals, VoidLast.Player.FarmingItemKind kind, string label)
    {
        foreach (var inv in Object.FindObjectsByType<VoidLast.Player.FpsInventory>(FindObjectsSortMode.None))
        {
            if (inv == null || (me != null && inv.gameObject == me.gameObject) || !inv.IsAlive || !inv.HasItem(kind)) continue;
            goals.Add(new MissionGoal { target = inv.transform, label = label + " (동료가 가지고 있음)" });
        }
    }

    /// <summary>살아 있는 대원 수 (온라인 = 모든 대원, 혼자 실행 = 씬의 대원). 화면 문구와 '혼자 남았을 때' 규칙에 쓴다</summary>
    public static int LivingPlayers()
    {
        int n = 0;
        if (Stage2NetworkBootstrap.IsOnline)
        {
            foreach (var p in FpsNetworkPlayer.All) if (p != null && p.Health != null && !p.Health.IsDead) n++;
            return n;
        }
        foreach (var h in Object.FindObjectsByType<VoidLast.Player.FpsHealth>(FindObjectsSortMode.None)) if (h.isActiveAndEnabled && !h.IsDead) n++;
        return n;
    }

    /// <summary>두 곳을 함께 작동하는 장치의 안내: 여럿이면 실제 제한 시간, 혼자면 제한이 없다</summary>
    public static string SyncHint(float window) => LivingPlayers() >= 2 ? Mathf.RoundToInt(window) + "초 안에 둘 다" : "둘 다, 시간 제한 없음";

    public static IFloorMission Current { get; private set; }

    public static void Register(IFloorMission mission) { Current = mission; }
    public static void Unregister(IFloorMission mission) { if (ReferenceEquals(Current, mission)) Current = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Current = null; }
}
