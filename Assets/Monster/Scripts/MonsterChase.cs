/* [ 코드 설명 ] 몬스터 한 마리의 "추격 한 번"을 기록하는 창구입니다. 학습형 추격 AI(개편 기획서 5번)가 이 기록을 받아 전술 점수를 고칩니다.
   - 추격 한 번 = 몬스터가 대원을 대상으로 정한 때부터, 그 대원을 GameBalance.chaseLoseSeconds(10초) 동안 놓칠 때까지.
     때리거나 스턴에 걸려도 끝나지 않고, 대상이 쓰러지면 그때 끝난다.
   - 각 AI가 대원을 알아챌 때마다 Contact(대원)를, 소리를 들으면 ContactNear(소리 위치)를 부른다.
     (소리를 낸 대원 = 그 위치에서 3m 안의 가장 가까운 살아 있는 대원)
   - 피해는 PlayLog.MonsterHit → ReportDamage, 스턴은 MonsterStun.Apply → OnStunned로 들어온다.
   - 끝날 때 Ended 이벤트로 Record를 내보내고, 이번 층 기록(FloorRecords)에 쌓는다. 층 씬을 새로 불러오면 비운다.
   AI가 도는 화면(방장·혼자 실행)에서만 기록된다. 복제본은 AI가 꺼져 있어 Contact가 불리지 않는다.
   MonsterHealth.Awake가 자동으로 붙인다. */
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VoidLast.Player;

namespace VoidLast.Monster
{
    [DisallowMultipleComponent]
    public sealed class MonsterChase : MonoBehaviour
    {
        public enum EndReason { Lost, TargetDown, Removed }

        public struct Record
        {
            public GameBalance.MonsterKind kind;
            public string monster;
            public string target;
            public float startTime;
            public float duration;
            public float damage;      // 이 추격 동안 이 몬스터가 대원들에게 준 피해
            public int hits;          // 맞힌 횟수
            public int stuns;         // 스턴당한 횟수
            public EndReason reason;
            public string tactic;     // 고른 전술 (학습 AI 전에는 항상 "정면 추격")

            public override string ToString() =>
                GameBalance.KindName(kind) + " → " + target + " " + duration.ToString("0.0") + "초, 피해 " + damage.ToString("0") + "(" + hits + "번), 스턴 " + stuns + ", 끝: "
                + (reason == EndReason.Lost ? "놓침" : reason == EndReason.TargetDown ? "대상 쓰러짐" : "사라짐");
        }

        /// <summary>지금 살아 있는 모든 몬스터의 추격 창구</summary>
        public static readonly List<MonsterChase> All = new List<MonsterChase>();
        /// <summary>이번 층에서 끝난 추격 기록</summary>
        public static readonly List<Record> FloorRecords = new List<Record>();
        public static event Action<MonsterChase> Started;
        public static event Action<Record> Ended;

        /// <summary>지금 누군가를 쫓고 있는 몬스터 수</summary>
        public static int ActiveCount { get { int n = 0; foreach (var c in All) if (c != null && c.Active) n++; return n; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear(); FloorRecords.Clear(); Started = null; Ended = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { if (mode == LoadSceneMode.Single) FloorRecords.Clear(); }

        public bool Active { get; private set; }
        public FpsHealth Target { get; private set; }
        public float StartedAt { get; private set; }
        public float LastContact { get; private set; }
        /// <summary>대상을 놓친 지 몇 초인가 (추격 중이 아니면 0)</summary>
        public float SinceContact => Active ? Time.time - LastContact : 0;
        public string Tactic { get; set; } = "정면 추격";
        public GameBalance.MonsterKind Kind { get; private set; }

        float damage;
        int hits, stuns;

        void Awake() => Kind = GameBalance.KindOf(gameObject);
        void OnEnable() => All.Add(this);
        void OnDisable()
        {
            All.Remove(this);
            if (Active) End(EndReason.Removed);
        }

        /// <summary>AI가 대원을 알아챘다 (봤다·만졌다·때리려 한다·쫓는 중 위치를 안다)</summary>
        public void Contact(FpsHealth player)
        {
            if (!isActiveAndEnabled || player == null || player.IsDead || !player.isActiveAndEnabled || StairSafeZone.Contains(player)) return;
            if (!Active)
            {
                Active = true; Target = player; StartedAt = LastContact = Time.time;
                damage = 0; hits = 0; stuns = 0; Tactic = "정면 추격";
                Started?.Invoke(this);
                return;
            }
            if (player == Target) LastContact = Time.time;
        }

        /// <summary>AI가 소리를 들었다: 그 위치 가까이 있는 대원을 알아챈 것으로 친다</summary>
        public void ContactNear(Vector3 point, float radius = 3f)
        {
            if (!isActiveAndEnabled) return;
            FpsHealth best = null;
            float bestDistance = radius * radius;
            foreach (var candidate in FindObjectsByType<FpsHealth>(FindObjectsInactive.Exclude))
            {
                if (candidate == null || candidate.IsDead) continue;
                float d = (candidate.transform.position - point).sqrMagnitude;
                if (d <= bestDistance) { best = candidate; bestDistance = d; }
            }
            if (best != null) Contact(best);
        }

        public void OnStunned() { if (Active) stuns++; }

        /// <summary>몬스터가 대원에게 피해를 줬다 (PlayLog.MonsterHit에서 부름)</summary>
        public static void ReportDamage(GameObject monster, float amount)
        {
            var chase = monster != null ? monster.GetComponent<MonsterChase>() : null;
            if (chase == null || !chase.Active || amount <= 0) return;
            chase.damage += amount; chase.hits++;
        }

        void Update()
        {
            if (!Active) return;
            if (Target == null) { End(EndReason.Removed); return; }
            if (Target.IsDead) { End(EndReason.TargetDown); return; }
            if (Time.time - LastContact >= GameBalance.Current.chaseLoseSeconds) End(EndReason.Lost);
        }

        void End(EndReason reason)
        {
            var record = new Record
            {
                kind = Kind,
                monster = name,
                target = Target != null ? NameOf(Target) : "(나감)",
                startTime = StartedAt,
                duration = (reason == EndReason.Lost ? LastContact : Time.time) - StartedAt,
                damage = damage, hits = hits, stuns = stuns,
                reason = reason,
                tactic = Tactic,
            };
            Active = false; Target = null;
            FloorRecords.Add(record);
            if (Debug.isDebugBuild) Debug.Log("[Chase] " + record);
            Ended?.Invoke(record);
        }

        static string NameOf(FpsHealth player)
        {
            var net = player.GetComponentInParent<FpsNetworkPlayer>();
            return net != null && !string.IsNullOrEmpty(net.Nickname) ? net.Nickname : player.name;
        }
    }
}
