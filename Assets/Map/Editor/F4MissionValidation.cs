#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Monster;
using VoidLast.Player;

/// <summary>
/// 4층 임무 규칙 확인: 4층 씬을 바로 실행(오프라인)한 상태에서 메뉴를 누르면 셀·밸브 → 발전기 고장·수리 → 스위치 → 전력 복구를 실제 판정 코드로 진행한다.
/// 기다리는 시간만 줄이고, 몬스터는 끄고, 가짜 동료 한 명을 세워 2인으로 확인한다. 씬은 저장하지 않는다.
/// </summary>
public static class F4MissionValidation
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static IEnumerator _run;
    static int _checks;

    [MenuItem("Tools/VOID LAST/Missions/Validate F4 Mission (play)")]
    public static void Run()
    {
        if (!EditorApplication.isPlaying || F4MissionDirector.Instance == null || F4MissionDirector.Instance.IsSpawned) { Debug.LogWarning("[F4Validation] 4층 씬을 바로 실행한 상태에서 누르세요"); return; }
        _checks = 0; _run = Steps(F4MissionDirector.Instance);
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
    }

    static void Tick()
    {
        try { if (EditorApplication.isPlaying && _run.MoveNext()) return; if (EditorApplication.isPlaying) Debug.Log("[F4Validation] PASS: " + _checks + " checks"); }
        catch (Exception e) { Debug.LogError("[F4Validation] FAIL: " + e.Message); }
        EditorApplication.update -= Tick;
    }

    static void Check(bool ok, string what) { _checks++; if (!ok) throw new Exception(what); }

    static IEnumerable Until(Func<bool> done, float seconds, string what)
    {
        float end = Time.time + seconds;
        while (!done()) { if (Time.time > end) throw new Exception("시간 초과: " + what); yield return null; }
        _checks++;
    }

    static IEnumerable Pause(float seconds) { for (float end = Time.time + seconds; Time.time < end;) yield return null; }

    static IEnumerator Steps(F4MissionDirector dir)
    {
        var type = typeof(F4MissionDirector);
        MethodInfo apply = type.GetMethod("TryApply", Hidden);
        Action<MissionInteractable.Kind, int, FpsInventory> use = (kind, i, bag) => apply.Invoke(dir, new object[] { kind, i, Vector3.zero, false, bag, 0ul });
        var me = Camera.main.GetComponentInParent<FpsHealth>();
        var bag0 = me.GetComponent<FpsInventory>();

        // 1) 소음·전력 복구 소리가 나는 자리는 몬스터가 걸어서 닿을 수 있어야 한다
        var blind = UnityEngine.Object.FindFirstObjectByType<BlindMonsterAI>();
        foreach (var d in new[] { dir.generatorStart, dir.switches[0], dir.switches[1] })
        {
            var path = new NavMeshPath();
            Check(NavMesh.SamplePosition(d.transform.position, out var hit, 3f, NavMesh.AllAreas) && NavMesh.SamplePosition(blind.transform.position, out var from, 3f, NavMesh.AllAreas) &&
                  NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete, "몬스터가 갈 수 없는 자리: " + d.name);
        }
        foreach (var m in UnityEngine.Object.FindObjectsByType<MonsterHealth>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        var mate = new GameObject("F4 Validation Mate").AddComponent<FpsHealth>();
        mate.transform.position = new Vector3(24f, 24f, -15f);

        // 2) 셀·밸브가 모자라면 가동되지 않는다
        use(MissionInteractable.Kind.GeneratorStart, 0, null);
        Check(dir.State.generator == 0, "준비 전에 가동됨");
        var ready = dir.State; ready.cells = (byte)dir.cellsNeeded;
        type.GetMethod("SetState", Hidden).Invoke(dir, new object[] { ready });
        for (int i = 0; i < dir.valves.Length; i++) use(MissionInteractable.Kind.CoolantValve, i, null);
        var lamps = GameObject.Find("VOID_LAST_Ship/F4_Power/Lights").GetComponentsInChildren<EmergencyLightFlicker>();
        Check(lamps.Length > 0 && lamps[0].GetComponent<Light>().color.g < 0.3f, "처음에는 붉은 비상등");

        // 3) 고장: 여유 시간에는 그대로, 지나면 떨어지고, 바닥에서 멈춘다. 고치면 이어지고 다시 고장 나지 않는다
        dir.generatorSeconds = 10f; dir.breakGraceSeconds = 1.5f; dir.breakLossPerSecond = 0.1f; dir.breakRange = new Vector2(0.4f, 0.4f);
        use(MissionInteractable.Kind.GeneratorStart, 0, null);
        foreach (var _ in Until(() => dir.State.genBroken, 8f, "고장")) yield return null;
        float at = dir.State.genProgress;
        foreach (var _ in Pause(1f)) yield return null;
        Check(Mathf.Approximately(dir.State.genProgress, at), "여유 시간에 떨어짐");
        foreach (var _ in Until(() => dir.State.genProgress < at - 0.05f, 3f, "늦으면 떨어짐")) yield return null;
        foreach (var _ in Pause(3f)) yield return null;
        Check(Mathf.Abs(dir.State.genProgress - dir.breakLossFloor) < 0.01f, "바닥 아래로 떨어짐 " + dir.State.genProgress);
        use(MissionInteractable.Kind.Generator, 0, bag0);
        Check(dir.State.genBroken == !bag0.HasItem(FarmingItemKind.ToolKit), "공구가 있어야만 수리됨");
        var fixedState = dir.State; fixedState.genBroken = false;
        type.GetMethod("SetState", Hidden).Invoke(dir, new object[] { fixedState });
        while (dir.State.generator == 1) { Check(!dir.State.genBroken, "두 번 고장"); yield return null; }
        Check(dir.State.generator == 2, "발전기 완료");

        // 4) 스위치: 둘이면 제한 시간이 지나 다시 내려가고, 함께 올리면 전기가 돌아온다
        dir.switchWindow = 1f;
        use(MissionInteractable.Kind.PowerSwitch, 0, null);
        foreach (var _ in Until(() => dir.State.switches == 0, 3f, "스위치 시간 초과")) yield return null;
        int heard = 0; Vector3 last = Vector3.zero;
        Action<Vector3, float> ear = (p, r) => { if (Mathf.Approximately(r, dir.surgeNoiseRadius)) { heard++; last = p; } };
        GunNoise.Emitted += ear;
        use(MissionInteractable.Kind.PowerSwitch, 0, null);
        use(MissionInteractable.Kind.PowerSwitch, 1, null);
        foreach (var _ in Until(() => dir.ExitUnlocked, 1f, "계단 이동 허용")) yield return null;
        foreach (var _ in Pause(15f)) yield return null;
        GunNoise.Emitted -= ear;
        Check(heard == dir.surgePulses, "큰 소리 횟수 " + heard);
        Check(last == dir.switches[1].transform.position, "큰 소리는 마지막 스위치에서");
        foreach (var l in lamps) Check(l.GetComponent<Light>().color.g > 0.8f, "흰 조명으로 바뀜: " + l.name);
        UnityEngine.Object.Destroy(mate.gameObject);
    }
}
#endif
