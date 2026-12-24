#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VoidLast.Monster;
using VoidLast.Player;

/// <summary>
/// 3층 임무 규칙 확인: 3층 씬을 바로 실행(오프라인)한 상태에서 메뉴를 누르면 서버 → 레버 → 상태 확인 → 전송·차단기 → 경보 → 탈출을 실제 판정으로 끝까지 돌린다.
/// 기다리는 시간만 줄이고, 몬스터는 끄고, 가짜 동료 한 명을 세워 2인으로 확인한다. 끝나면 2층으로 넘어간다. 씬은 저장하지 않는다.
/// </summary>
public static class F3MissionValidation
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static IEnumerator _run;
    static int _checks;

    [MenuItem("Tools/VOID LAST/Missions/Validate F3 Mission (play)")]
    public static void Run()
    {
        if (!EditorApplication.isPlaying || F3MissionDirector.Instance == null || F3MissionDirector.Instance.IsSpawned) { Debug.LogWarning("[F3Validation] 3층 씬을 바로 실행한 상태에서 누르십시오"); return; }
        _checks = 0; _run = Steps(F3MissionDirector.Instance);
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
    }

    static void Tick()
    {
        try { if (EditorApplication.isPlaying && _run.MoveNext()) return; if (EditorApplication.isPlaying) Debug.Log("[F3Validation] PASS: " + _checks + " checks"); }
        catch (Exception e) { Debug.LogError("[F3Validation] FAIL: " + e.Message); }
        EditorApplication.update -= Tick;
    }

    static void Check(bool ok, string what) { _checks++; if (!ok) throw new Exception(what); }

    static IEnumerator Until(Func<bool> done, float seconds, string what)
    {
        float end = Time.time + seconds;
        while (!done()) { if (Time.time > end) throw new Exception("시간 초과: " + what); yield return null; }
        _checks++;
    }

    static void Move(FpsHealth who, Vector3 to)
    {
        var body = who.GetComponent<CharacterController>();
        if (body != null) body.enabled = false;
        who.transform.position = to;
        if (body != null) body.enabled = true;
        Physics.SyncTransforms();
    }

    static IEnumerator Steps(F3MissionDirector dir)
    {
        var type = typeof(F3MissionDirector);
        MethodInfo apply = type.GetMethod("TryApply", Hidden), pull = type.GetMethod("PullLever", Hidden);
        Action<MissionInteractable.Kind, int> use = (kind, i) => apply.Invoke(dir, new object[] { kind, i, Vector3.zero, false });
        Action<string, object> set = (name, value) => type.GetField(name, Hidden).SetValue(dir, value);
        foreach (var m in UnityEngine.Object.FindObjectsByType<MonsterHealth>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        var me = Camera.main.GetComponentInParent<FpsHealth>();
        var mate = new GameObject("F3 Validation Mate").AddComponent<FpsHealth>();
        mate.transform.position = new Vector3(7f, 16f, -12f);
        var doors = StairDoorController.Instance;
        int a = doors.FindDoor('A'), b = doors.FindDoor('B');

        // 1) 서버: 시간이 지나면 모두 꺼지고, 시간 안이면 켜진 채로 남는다
        float window = dir.serverWindowSeconds;
        dir.serverWindowSeconds = 1f;
        use(MissionInteractable.Kind.ServerRack, 0);
        foreach (var _ in Wait(Until(() => dir.State.servers == 1 && dir.State.serverClock > 0, 0.5f, "첫 서버를 켜면 시간이 흐른다"))) yield return null;
        foreach (var _ in Wait(Until(() => dir.State.servers == 0, 3f, "서버 제한 시간"))) yield return null;
        dir.serverWindowSeconds = window;
        for (int i = 0; i < 3; i++) use(MissionInteractable.Kind.ServerRack, i);

        // 2) 레버: 신호가 0.5초씩 끊겨도 이어진다
        dir.leverSeconds = 2f;
        float next = 0f, limit = Time.time + 6f;
        while (!dir.State.bridgeOpen)
        {
            if (Time.time > limit) throw new Exception("레버: 신호가 0.5초 끊기면 처음부터 다시 함");
            if (Time.time >= next) { next = Time.time + 0.5f; for (int i = 0; i < 2; i++) pull.Invoke(dir, new object[] { i, null }); }
            yield return null;
        }

        // 3) 상태 확인 뒤, 여럿이면 감시 화면도 안내한다
        use(MissionInteractable.Kind.BridgeStatus, 0);
        var goals = new List<MissionGoal>();
        dir.CollectGoals(me, goals);
        Check(goals.Exists(g => g.target == dir.routeDownload.transform) && goals.Exists(g => g.target == dir.monsterMonitor.transform), "전송 전 안내: 단말 + 감시 화면");

        // 4) 전송: 첫 차단기는 firstTripSeconds 뒤, 제한 시간은 살아 있는 대원 수에 맞춤
        dir.downloadSeconds = 24f; dir.firstTripSeconds = 4f;
        use(MissionInteractable.Kind.RouteDownload, 0);
        float started = Time.time;
        foreach (var _ in Wait(Until(() => dir.State.breaker != 0, 12f, "첫 차단기"))) yield return null;
        Check(Time.time - started > 3.5f, "첫 차단기가 너무 빨리 내려감");
        Check(Mathf.Abs(dir.State.breakerClock - GameBalance.BreakerSeconds(2)) <= 1f, "2인 차단기 시간");
        mate.TakeDamage(1000f);
        foreach (var _ in Wait(Until(() => Mathf.Abs(dir.State.breakerClock - GameBalance.BreakerSeconds(1)) <= 2f, 1f, "혼자 남으면 차단기 시간이 늘어남"))) yield return null;
        mate.Revive(100f);
        use(MissionInteractable.Kind.Breaker, dir.State.breaker - 1);
        Check(dir.State.breaker == 0, "차단기 복구");
        foreach (var _ in Wait(Until(() => dir.State.breaker != 0, 12f, "둘째 차단기"))) yield return null;
        set("_breakerDeadline", Time.time);
        foreach (var _ in Wait(Until(() => dir.State.penalties == 1 && dir.State.breaker == 0, 2f, "복구 실패"))) yield return null;
        foreach (var _ in Wait(Until(() => dir.State.breaker != 0, 20f, "셋째 차단기"))) yield return null;
        use(MissionInteractable.Kind.Breaker, dir.State.breaker - 1);
        foreach (var _ in Wait(Until(() => dir.State.download == 2, 20f, "전송 완료"))) yield return null;

        // 5) 경보: 계단 문 앞에 서 있어도 열리지 않고, 끝나면 둘 다 열린다
        dir.alarmSeconds = 4f;
        foreach (float x in new[] { -44f, -40.5f })
        {
            Move(me, new Vector3(x, 16.1f, 0f));
            use(MissionInteractable.Kind.FinalTransmit, 0);
            Check(dir.State.transmit == 0, "계단실·문 앞에 대원이 있으면 최종 전송 거부 x=" + x);
        }
        foreach (var _ in Wait(Until(() => doors.IsOpen(a), 3f, "평소에는 문 앞에 서면 열림"))) yield return null;
        Move(me, new Vector3(-37f, 16.1f, 0f));
        foreach (var _ in Wait(Until(() => !doors.IsOpen(a), 3f, "떠나면 문이 닫힘"))) yield return null;
        use(MissionInteractable.Kind.FinalTransmit, 0);
        Check(dir.State.transmit == 1, "최종 전송 시작");
        Move(me, new Vector3(-40.5f, 16.1f, 0f));
        bool stayedShut = true;
        while (dir.State.transmit == 1) { stayedShut &= !doors.IsOpen(a) && !doors.IsOpen(b); yield return null; }
        Check(stayedShut, "경보 중 계단 문이 열림");
        foreach (var _ in Wait(Until(() => doors.IsOpen(a) && doors.IsOpen(b), 1f, "경보가 끝나면 계단 문 열림"))) yield return null;

        // 6) 탈출: 잠깐 나와도 시간은 그대로, 시간이 끝났을 때 계단실이 비어 있으면 다시 고르고, 문이 닫힐 때 밖에 남은 대원만 쓰러진다
        Move(me, new Vector3(-44f, 16.1f, 0f));
        foreach (var _ in Wait(Until(() => dir.State.exitSide == 1 && dir.State.clock > 0, 1f, "A 계단으로 정해짐"))) yield return null;
        Check(Mathf.Abs(dir.State.clock - GameBalance.Current.floor3EscapeSeconds) <= 1f, "문이 닫히기까지 남은 시간");
        Move(me, new Vector3(-38f, 16.1f, 0f));
        for (float end = Time.time + 1.5f; Time.time < end;) yield return null;
        Check(dir.State.exitSide == 1 && dir.State.clock > 0 && dir.State.clock < GameBalance.Current.floor3EscapeSeconds, "잠깐 나와도 계단과 시간은 그대로");
        set("_escapeEnd", Time.time);
        foreach (var _ in Wait(Until(() => dir.State.exitSide == 0 && dir.State.transmit == 2, 1f, "빈 계단실로 시간이 끝나면 다시 고르기"))) yield return null;
        Check(!me.IsDead && !mate.IsDead, "빈 계단실로 시간이 끝나도 쓰러지지 않음");
        Move(me, new Vector3(-44f, 16.1f, 0f));
        foreach (var _ in Wait(Until(() => dir.State.clock > 0, 1f, "다시 들어감"))) yield return null;
        set("_escapeEnd", Time.time);
        foreach (var _ in Wait(Until(() => dir.State.transmit == 3, 1f, "문 닫힘"))) yield return null;
        Check(mate.IsDead && !me.IsDead, "밖에 남은 대원만 쓰러진다");
        UnityEngine.Object.Destroy(mate.gameObject);   // 오프라인 층 이동(FloorTransition.LocalPlayer)이 가짜 동료를 나로 고르지 않게
    }

    static IEnumerable Wait(IEnumerator inner) { while (inner.MoveNext()) yield return null; }
}
#endif
