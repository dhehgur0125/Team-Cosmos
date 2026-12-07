/* [ 코드 설명 ] 숨는 모습을 알아챈 몬스터가 그 캐비닛을 열러 가서 대원을 끌어냅니다 (방장·혼자 실행에서만).
   FpsHiding.Notice가 붙여 준다: 눈 있는 몬스터가 들어가는 모습을 봄 (눈 없는 몬스터 문 소리 규칙은 2026-12-07 삭제).
   - 그동안 원래 AI는 잠깐 끄고 이 스크립트가 길 찾기(NavMeshAgent)를 맡는다. 속도는 그 몬스터의 추격 속도.
   - 캐비닛 앞에 오면 문을 열고 대원을 끌어낸다: 그 몬스터의 피해만큼, 그리고 공격 뒤처럼 2~3초 멈춘다(도망칠 틈).
   - 대원이 먼저 나왔거나, 스턴에 걸렸거나, 25초 안에 못 가면 그만두고 원래 AI로 돌아간다. */
using System;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Player;

namespace VoidLast.Monster
{
    [DisallowMultipleComponent]
    public sealed class CabinetHunter : MonoBehaviour
    {
        enum State { Idle, Going, Opening }

        /// <summary>몬스터가 캐비닛을 열어 대원을 끌어냈을 때 (몬스터, 캐비닛, 대원) — 학습 AI·기록용</summary>
        public static event Action<GameObject, HideCabinet, FpsHealth> PulledOut;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => PulledOut = null;

        bool blindSearch;
        State state;
        HideCabinet cabinet;
        FpsHiding target;
        Behaviour ai;
        NavMeshAgent agent;
        MonsterStun stun;
        MonsterHealth health;
        float speed, damage, deadline, pauseEnd, nextPath, stuckSince;
        Vector3 point, lastPos;

        public bool Busy => state != State.Idle;
        public HideCabinet Target => cabinet;

        /// <summary>이 몬스터가 캐비닛을 열러 가게 한다. 이미 다른 캐비닛으로 가는 중이거나 갈 수 없으면 false</summary>
        public static bool Assign(GameObject monster, HideCabinet cabinet, FpsHiding hiding)
        {
            if (monster == null || cabinet == null || hiding == null) return false;
            var hunter = monster.GetComponent<CabinetHunter>();
            if (hunter == null) hunter = monster.AddComponent<CabinetHunter>();
            return hunter.Begin(cabinet, hiding);
        }

        public static bool AssignSearch(GameObject monster, HideCabinet cabinet)
        {
            if (monster == null || cabinet == null) return false;
            var chase = monster.GetComponent<MonsterChase>();
            if (chase == null || !chase.Active || !chase.UsesLearning) return false;
            var hunter = monster.GetComponent<CabinetHunter>();
            if (hunter == null) hunter = monster.AddComponent<CabinetHunter>();
            return hunter.Begin(cabinet, null);
        }

        bool Begin(HideCabinet c, FpsHiding t)
        {
            if (state != State.Idle) return false;
            agent = GetComponent<NavMeshAgent>();
            stun = GetComponent<MonsterStun>();
            health = GetComponent<MonsterHealth>();
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;
            if (stun != null && stun.IsStunned) return false;
            if (!AdaptiveChaseDirector.Authority || StairSafeZone.NearDoor(c.transform.position)) return false;
            if (!MonsterChase.SafeGoal(agent, c.MonsterPoint(agent.radius), out var destination)) return false;
            var chase = GetComponent<MonsterChase>();
            if (t != null && chase != null && !chase.Observe(c.OutsidePoint)) return false;
            blindSearch = t == null;
            ai = FindAi();
            cabinet = c; target = t;
            speed = agent.speed; damage = 30f;
            if (GameBalance.TryGetStatsOf(GameBalance.KindOf(gameObject), out var stats)) { speed = stats.chaseSpeed; damage = stats.damage; }
            GetComponent<MonsterMelee>()?.Cancel();
            if (ai != null) ai.enabled = false;
            point = destination;
            agent.stoppingDistance = 0.3f;
            if (NavMesh.SamplePosition(point, out var hit, 1.5f, NavMesh.AllAreas)) point = hit.position;
            agent.isStopped = false;
            agent.speed = speed;
            agent.SetDestination(point);
            nextPath = Time.time + 0.5f;
            deadline = Time.time + 25f;
            stuckSince = -1f; lastPos = transform.position;
            state = State.Going;
            return true;
        }

        Behaviour FindAi()
        {
            Behaviour b = GetComponent<EyedMonsterAI>();
            if (b == null) b = GetComponent<BlindMonsterAI>();
            if (b == null) b = GetComponent<BlindLargeMonsterAI>();
            if (b == null) b = GetComponent<FrogMonsterAI>();
            if (b == null) b = GetComponent<SmallMonsterAI>();
            return b;
        }

        void Update()
        {
            if (state == State.Idle) return;
            if (blindSearch && !AdaptiveChaseDirector.Enabled) { End(); return; }
            if (health == null || health.IsDead || (stun != null && stun.IsStunned) || agent == null || !agent.enabled || !agent.isOnNavMesh) { End(); return; }
            if (state == State.Going)
            {
                // 대원이 먼저 나왔으면(또는 사라졌으면) 원래 AI가 바로 이어서 쫓는다
                if (cabinet == null || (!blindSearch && (target == null || target.Cabinet != cabinet.id)) || Time.time > deadline) { End(); return; }
                agent.speed = speed;
                if (Time.time >= nextPath) { nextPath = Time.time + 0.5f; agent.SetDestination(point); }
                Vector3 flat = point - transform.position; flat.y = 0f;
                Vector3 toCabinet = cabinet.transform.position - transform.position; toCabinet.y = 0f;
                bool arrived = flat.magnitude <= 0.6f
                    || (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.4f && toCabinet.magnitude <= agent.radius + 2.2f);
                // 캐비닛 바로 근처에서 더 못 다가가면(다른 몸·소품에 막힘, 2인 시험에서 1.8m 앞에서 멈춘 적 있음) 그 자리에서 연다
                if (!arrived)
                {
                    if ((transform.position - lastPos).sqrMagnitude > 0.15f * 0.15f) { lastPos = transform.position; stuckSince = -1f; }
                    else if (stuckSince < 0f) stuckSince = Time.time;
                    else if (Time.time - stuckSince > 1f)
                    {
                        if (toCabinet.magnitude <= agent.radius + 3.2f) arrived = true;
                        else { agent.ResetPath(); agent.SetDestination(point); stuckSince = Time.time; }   // 멀면 길을 다시 찾음
                    }
                }
                if (arrived) Open();
            }
            else
            {
                Face(cabinet != null ? cabinet.OutsidePoint : transform.position + transform.forward);
                if (Time.time >= pauseEnd) End();
            }
        }

        void Open()
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            Face(cabinet.OutsidePoint);
            // Occupancy is checked ONLY after physically arriving and opening the cabinet.
            cabinet.OpenFor(1.5f);
            FloorTransition.Instance?.BroadcastCabinetInspection(cabinet.id);
            if (blindSearch) target = FpsHiding.OccupantOf(cabinet.id);
            var victim = target != null ? target.Health : null;
            if (target != null) target.ServerExit(true, gameObject);
            if (victim != null && !victim.IsDead)
            {
                GetComponent<MonsterChase>()?.Contact(victim);
                victim.TakeDamage(damage);
                PlayLog.MonsterHit(gameObject, damage);
            }
            if (victim != null) PulledOut?.Invoke(gameObject, cabinet, victim);
            Debug.Log("[Hide] " + name + "가 캐비닛 " + cabinet.id + "을 열어 대원을 끌어냄 (피해 " + damage + ")");
            pauseEnd = Time.time + (GameBalance.Immortal ? GameBalance.RandomAttackPause() : 2f);
            state = State.Opening;
        }

        void Face(Vector3 at)
        {
            Vector3 d = at - transform.position; d.y = 0f;
            if (d.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 360f * Time.deltaTime);
        }

        void End()
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
            if (ai != null) ai.enabled = true;
            state = State.Idle; cabinet = null; target = null; blindSearch = false;
        }

        void OnDisable() { if (state != State.Idle) End(); }
    }
}
