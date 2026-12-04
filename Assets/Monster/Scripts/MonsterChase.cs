using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using VoidLast.Player;

namespace VoidLast.Monster
{
    [DisallowMultipleComponent]
    public sealed class MonsterChase : MonoBehaviour
    {
        public enum EndReason { Lost, TargetDown, Removed }
        [Serializable]
        public struct Record
        {
            public GameBalance.MonsterKind kind;
            public string monster, target, tactic;
            public float startTime, duration, damage;
            public int hits, stuns;
            public EndReason reason;
            public bool learnedTactic, forcedHide;
            public ChaseTactic learningTactic;
            public ChaseContext learningContext;
            public override string ToString() => monster + " / " + tactic + " / " + reason + " / 피해 " + damage + " / 스턴 " + stuns;
        }
        public static readonly List<MonsterChase> All = new List<MonsterChase>();
        public static readonly List<Record> FloorRecords = new List<Record>();
        public static event Action<MonsterChase> Started;
        public static event Action<Record> Ended;
        public static int ActiveCount { get { int n = 0; foreach (var c in All) if (c != null && c.Active) n++; return n; } }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear(); FloorRecords.Clear(); Started = null; Ended = null;
            SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded;
        }
        static void SceneLoaded(Scene s, LoadSceneMode mode) { if (mode == LoadSceneMode.Single) FloorRecords.Clear(); }
        public bool Active { get; private set; }
        public FpsHealth Target { get; private set; }
        public float StartedAt { get; private set; }
        public float LastContact { get; private set; }
        public float SinceContact => Active ? Time.time - LastContact : 0;
        public string Tactic { get; set; } = "정면 추격";
        public GameBalance.MonsterKind Kind { get; private set; }
        public ChaseTactic SelectedTactic => AdaptiveChaseDirector.Enabled ? learningTactic : ChaseTactic.Direct;
        public bool UsesLearning => learnedTactic && AdaptiveChaseDirector.Enabled;
        public Vector3 LastObserved { get; private set; }
        public bool Blocked => AdaptiveChaseDirector.Enabled && !Active && !AdaptiveChaseDirector.EscapeRush &&
            (Time.time < nextChase || ActiveCount >= AdaptiveChaseDirector.MaxPursuers);
        public float CooldownRemaining => Mathf.Max(0, nextChase - Time.time);
        public Vector3 LastHitDirection { get; private set; }
        public float LastHitTime { get; private set; } = float.NegativeInfinity;
        float damage, nextChase, tacticUntil, nextSearch;
        int hits, stuns, flankSide;
        bool learnedTactic, forcedHide, hasGoal, steeringDone;
        ChaseTactic learningTactic;
        ChaseContext learningContext;
        Vector3 goal, previousObserved, observedDirection;
        readonly HashSet<int> inspected = new HashSet<int>();
        MonsterHealth health;
        void Awake() { Kind = GameBalance.KindOf(gameObject); health = GetComponent<MonsterHealth>(); }
        void OnEnable() { All.Add(this); if (health != null) health.Damaged += OnHit; }
        void OnDisable() { All.Remove(this); if (health != null) health.Damaged -= OnHit; if (Active) End(EndReason.Removed); }
        public void ReportIncoming(Vector3 position)
        {
            LastHitDirection = Vector3.ProjectOnPlane(position - transform.position, Vector3.up).normalized; LastHitTime = Time.time;
        }
        void OnHit(GameObject attacker, Vector3 position)
        {
            LastHitDirection = Vector3.ProjectOnPlane(position - transform.position, Vector3.up).normalized; LastHitTime = Time.time;
        }
        public bool Contact(FpsHealth player)
        {
            if (player == null || player.IsDead || !player.isActiveAndEnabled || StairSafeZone.Contains(player)) return false;
            return Observe(player.transform.position, player);
        }
        public bool ContactNear(Vector3 point, float radius = 3f)
        {
            FpsHealth best = null; float distance = radius * radius;
            foreach (var p in FindObjectsByType<FpsHealth>(FindObjectsInactive.Exclude))
            {
                if (p == null || p.IsDead || StairSafeZone.Contains(p)) continue;
                float d = (p.transform.position - point).sqrMagnitude;
                if (d < distance) { distance = d; best = p; }
            }
            // The noise position, never the nearby player's undisclosed position, drives navigation.
            return Observe(point, best);
        }
        public bool Observe(Vector3 point, FpsHealth target = null)
        {
            if (!isActiveAndEnabled || !AdaptiveChaseDirector.Authority || StairSafeZone.Contains(point) || Blocked) return false;
            if (!Active)
            {
                Active = true; Target = target; StartedAt = LastContact = Time.time;
                LastObserved = previousObserved = point; observedDirection = Vector3.zero;
                damage = 0; hits = stuns = 0; forcedHide = hasGoal = steeringDone = false; inspected.Clear(); nextSearch = 0;
                learnedTactic = AdaptiveChaseDirector.Enabled;
                learningTactic = AdaptiveChaseDirector.Select(this, out learningContext);
                Tactic = LearningPolicy.Label(learningTactic);
                int rank = 0; foreach (var c in All) { if (c == this) break; if (c != null && c.Active) rank++; }
                flankSide = (rank & 1) == 0 ? 1 : -1; // simultaneous pursuers use opposite sides
                tacticUntil = Time.time + (learningTactic == ChaseTactic.Ambush ? GameBalance.Current.learningAmbushSeconds : GameBalance.Current.learningSteerSeconds);
                Started?.Invoke(this); return true;
            }
            Vector3 delta = Vector3.ProjectOnPlane(point - previousObserved, Vector3.up);
            if (delta.sqrMagnitude > 0.04f && delta.sqrMagnitude < 144f) observedDirection = delta.normalized;
            previousObserved = LastObserved = point; LastContact = Time.time;
            if (target != null) Target = target;
            return true;
        }
        public void OnStunned()
        {
            if (Active) stuns++;
            AdaptiveChaseDirector.RecordStun(LastHitDirection, Time.time - LastHitTime < 2f);
        }
        public static void ReportDamage(GameObject monster, float amount)
        {
            var c = monster != null ? monster.GetComponent<MonsterChase>() : null;
            if (c == null || !c.Active || amount <= 0) return; c.damage += amount; c.hits++;
        }
        void Update()
        {
            if (!Active) return;
            if (Target != null && FpsHiding.IsConcealed(Target)) forcedHide = true; // reward only; never used as a search destination
            if (Target != null && Target.IsDead) { End(EndReason.TargetDown); return; }
            var hunter = GetComponent<CabinetHunter>();
            if (hunter != null && hunter.Busy) return;
            float timeout = Mathf.Max(GameBalance.Current.chaseLoseSeconds, AdaptiveChaseDirector.SearchSeconds(GameBalance.Current.chaseLoseSeconds));
            if (SinceContact >= timeout) { End(EndReason.Lost); return; }
            if (!UsesLearning || SelectedTactic != ChaseTactic.SearchHiding || SinceContact < 0.8f || Time.time < nextSearch) return;
            nextSearch = Time.time + 1f;
            var agent = GetComponent<NavMeshAgent>();
            if (agent == null || !agent.enabled || !agent.isOnNavMesh || GetComponent<MonsterStun>()?.IsStunned == true) return;
            HideCabinet best = null; float nearest = float.PositiveInfinity;
            foreach (var cabinet in FindObjectsByType<HideCabinet>(FindObjectsInactive.Exclude))
            {
                // Search candidates depend only on last observed position, NOT occupancy.
                if (inspected.Contains(cabinet.GetInstanceID()) || (cabinet.transform.position - LastObserved).sqrMagnitude > 100f) continue;
                if (!SafeGoal(agent, cabinet.MonsterPoint(agent.radius), out var sampled)) continue;
                float d = (sampled - transform.position).sqrMagnitude;
                if (d < nearest) { nearest = d; best = cabinet; }
            }
            if (best != null) { inspected.Add(best.GetInstanceID()); CabinetHunter.AssignSearch(gameObject, best); }
        }
        public void End(EndReason reason)
        {
            if (!Active) return;
            var record = new Record { kind = Kind, monster = name, target = Target != null ? Target.name : "소리", startTime = StartedAt,
                duration = (reason == EndReason.Lost ? LastContact : Time.time) - StartedAt, damage = damage, hits = hits, stuns = stuns,
                reason = reason, tactic = Tactic, learnedTactic = learnedTactic, forcedHide = forcedHide, learningTactic = learningTactic, learningContext = learningContext };
            Active = false; Target = null; nextChase = Time.time + (AdaptiveChaseDirector.Enabled ? AdaptiveChaseDirector.ChaseInterval : 0);
            FloorRecords.Add(record); if (FloorRecords.Count > 512) FloorRecords.RemoveAt(0);
            Ended?.Invoke(record);
        }
        public Vector3 VisibleDestination(Vector3 observed, NavMeshAgent agent, float attackDistance) => Route(observed, agent, attackDistance);
        public Vector3 Route(Vector3 observed, NavMeshAgent agent, float attackDistance = 1f)
        {
            if (!UsesLearning || !Active || steeringDone || agent == null || !agent.enabled || !agent.isOnNavMesh) return observed;
            var tactic = SelectedTactic;
            if (tactic == ChaseTactic.Direct || tactic == ChaseTactic.Isolate || tactic == ChaseTactic.SearchHiding) return observed;
            if (Time.time > tacticUntil) { steeringDone = true; return observed; }
            if (tactic == ChaseTactic.Listen)
            {
                // Brief listening pause, then follow the latest actually heard point.
                if (Time.time - StartedAt < GameBalance.Current.learningListenSeconds) return transform.position;
                return LastObserved;
            }
            if (hasGoal)
            {
                if ((goal - transform.position).sqrMagnitude < 1.44f && tactic != ChaseTactic.Ambush) { steeringDone = true; return observed; }
                return goal;
            }
            if ((observed - transform.position).sqrMagnitude <= (attackDistance + 0.5f) * (attackDistance + 0.5f)) return observed;
            Vector3 direction = Vector3.ProjectOnPlane(observed - transform.position, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, direction) * flankSide;
            float width = GameBalance.Current.learningFlankDistance;
            Vector3 proposed;
            if (tactic == ChaseTactic.Ambush)
                proposed = observed + (observedDirection.sqrMagnitude > 0.01f ? observedDirection : direction) * width;
            else if (tactic == ChaseTactic.AvoidShooter)
            {
                var incoming = Time.time - LastHitTime < 10f && LastHitDirection.sqrMagnitude > 0.1f ? LastHitDirection : direction;
                side = Vector3.Cross(Vector3.up, incoming) * flankSide;
                proposed = transform.position + side * width - incoming;
            }
            else proposed = observed + side * width - direction;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt == 1) proposed -= side * width * 2;
                if (!SafeGoal(agent, proposed, out var sample)) continue;
                goal = sample; hasGoal = true; return goal;
            }
            steeringDone = true; return observed;
        }
        public static bool SafeGoal(NavMeshAgent agent, Vector3 point, out Vector3 result)
        {
            result = point;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh || StairSafeZone.NearDoor(point)) return false;
            if (!NavMesh.SamplePosition(point, out var hit, 1.2f, agent.areaMask) || StairSafeZone.NearDoor(hit.position)
                || Mathf.Abs(hit.position.y - agent.transform.position.y) > 2f) return false;
            var path = new NavMeshPath();
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            float length = 0; var corners = path.corners;
            for (int i = 0; i < corners.Length; i++)
            {
                if (StairSafeZone.Contains(corners[i])) return false;
                if (i > 0) length += Vector3.Distance(corners[i - 1], corners[i]);
            }
            if (length > Vector3.Distance(agent.transform.position, hit.position) * 2.5f + 6f) return false;
            result = hit.position; return true;
        }
        public FpsHealth IsolatedVisible(MonsterVision vision, FpsHealth fallback)
        {
            if (!UsesLearning || SelectedTactic != ChaseTactic.Isolate || vision == null) return fallback;
            var visible = new List<FpsHealth>();
            foreach (var p in FindObjectsByType<FpsHealth>(FindObjectsInactive.Exclude)) if (vision.CanSee(p)) visible.Add(p);
            FpsHealth best = vision.CanSee(fallback) ? fallback : null; float bestScore = float.NegativeInfinity;
            foreach (var p in visible)
            {
                float nearest = 20f;
                foreach (var other in visible) if (other != p) nearest = Mathf.Min(nearest, Vector3.Distance(p.transform.position, other.transform.position));
                float score = nearest - Vector3.Distance(transform.position, p.transform.position) * 0.15f;
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }
    }
}
