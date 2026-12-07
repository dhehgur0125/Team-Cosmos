/*
[ 코드 설명 ] 몬스터 기절 연출 (개편 12-07: 스턴 5초).
 몬스터 에셋에 기절 전용 동작이 없어서, 몬스터마다 있는 '쓰러지는 동작'(Dead 상태의 Death 클립)을 기절에 쓴다.
  - 맞으면: 약 1초 만에 바닥에 쓰러지고, 스턴이 끝날 때까지 쓰러진 자세로 멈춰 있다 (발이 바닥에 묻히지 않음)
  - 쓰러져 있는 동안: 몸에서 푸른 전기 스파크 + 깜빡이는 빛 (스턴 총에 맞았다는 표시)
  - 끝나면: 0.7초에 걸쳐 일어나는 자세로 돌아간다
 기절 여부는 AI 상태(Mode.Stunned)로 판단하므로, 몬스터 상태가 동기화되는 다른 대원 화면에서도 같이 보인다.
 천장에 붙은 채 기절한 개구리는 쓰러지지 않고(떨어지지 않으므로) 스파크만.
 몬스터 애니메이션 스크립트(MonsterStateAnimation 등)가 상태를 바꾼 뒤에 덮어써야 하므로 늦게 실행한다.
 MonsterStun이 붙을 때 함께 붙는다(MonsterStun.Awake).
*/
using UnityEngine;

namespace VoidLast.Monster
{
    [DisallowMultipleComponent, DefaultExecutionOrder(1000)]
    public sealed class MonsterStunVisual : MonoBehaviour
    {
        const float CollapseSeconds = 1.0f, RiseSeconds = 0.7f;
        static readonly int DeadState = Animator.StringToHash("Base Layer.Dead");
        static readonly int LocomotionState = Animator.StringToHash("Base Layer.Locomotion");
        static GameObject _sparkPrefab;

        EyedMonsterAI eyed; BlindMonsterAI blind; BlindLargeMonsterAI blindLarge; FrogMonsterAI frog; SmallMonsterAI small;
        MonsterHealth health;
        Animator animator;
        float height = 2f, collapseSpeed = 1f;
        bool wasStunned, collapsed, holding, recovering;
        ParticleSystem sparks;
        Light glow;

        void Awake()
        {
            eyed = GetComponent<EyedMonsterAI>(); blind = GetComponent<BlindMonsterAI>(); blindLarge = GetComponent<BlindLargeMonsterAI>();
            frog = GetComponent<FrogMonsterAI>(); small = GetComponent<SmallMonsterAI>(); health = GetComponent<MonsterHealth>();
            animator = GetComponentInChildren<Animator>(true);
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
                height = Mathf.Max(0.5f, b.size.y);
            }
        }

        bool Stunned()
        {
            if (health != null && health.IsDead) return false;
            if (eyed != null) return eyed.State == EyedMonsterAI.Mode.Stunned;
            if (blind != null) return blind.State == BlindMonsterAI.Mode.Stunned;
            if (blindLarge != null) return blindLarge.State == BlindLargeMonsterAI.Mode.Stunned;
            if (frog != null) return frog.State == FrogMonsterAI.Mode.Stunned;
            if (small != null) return small.State == SmallMonsterAI.Mode.Stunned;
            return false;
        }

        bool CanCollapse => animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null
                            && animator.HasState(0, DeadState) && !(frog != null && frog.Attached);

        void LateUpdate()
        {
            bool stunned = Stunned();
            if (stunned && !wasStunned) Begin();
            else if (!stunned && wasStunned) End();
            wasStunned = stunned;

            // 일어나기: 스턴이 끝난 다음 프레임에 아직 쓰러진 자세 그대로면(다른 스크립트가 공격 등으로 바꾸지 않았으면) 서 있는 자세로 천천히
            if (recovering && animator != null)
            {
                recovering = false;
                if (animator.GetCurrentAnimatorStateInfo(0).fullPathHash == DeadState && !animator.IsInTransition(0))
                    animator.CrossFadeInFixedTime(LocomotionState, RiseSeconds, 0, 0f);
            }

            if (collapsed && animator != null)
            {
                // 다른 애니메이션 스크립트가 기절 중 상태를 바꿨으면 다시 쓰러진 자세로
                var info = animator.GetCurrentAnimatorStateInfo(0);
                bool inDead = info.fullPathHash == DeadState || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).fullPathHash == DeadState);
                if (!inDead) { animator.speed = 1f; animator.CrossFadeInFixedTime(DeadState, 0.2f, 0, 0f); holding = false; }
                else if (!holding && !animator.IsInTransition(0) && info.normalizedTime >= 0.97f) { animator.speed = 0f; holding = true; }   // 쓰러진 마지막 자세로 멈춤
                else if (!holding) animator.speed = collapseSpeed;   // 다른 스크립트가 속도를 1로 되돌려도 약 1초 만에 쓰러지게
            }
            if (glow != null) glow.intensity = stunned ? (Random.value < 0.35f ? 0.2f : 2.2f) : Mathf.MoveTowards(glow.intensity, 0f, Time.deltaTime * 6f);
        }

        void Begin()
        {
            SetEffects(true);
            collapsed = CanCollapse;
            if (!collapsed) return;
            // 쓰러지는 동작을 약 1초 만에 (클립 길이가 몬스터마다 1~3초라 속도를 맞춘다)
            float clip = 1f;
            foreach (var c in animator.runtimeAnimatorController.animationClips) if (c.name.Contains("Death")) { clip = c.length; break; }
            holding = false;
            collapseSpeed = Mathf.Clamp(clip / CollapseSeconds, 1f, 3f);
            animator.speed = collapseSpeed;
            animator.CrossFadeInFixedTime(DeadState, 0.12f, 0, 0f);
        }

        void End()
        {
            SetEffects(false);
            if (!collapsed) return;
            collapsed = false; holding = false;
            if (animator == null) return;
            animator.speed = 1f;
            recovering = true;   // 다음 프레임에 확인 (이번 프레임에 AI 쪽 애니메이션이 다음 상태로 바꾸는 중일 수 있음)
        }

        void SetEffects(bool on)
        {
            if (on && sparks == null)
            {
                if (_sparkPrefab == null) _sparkPrefab = Resources.Load<GameObject>("Effects/MonsterStunSparks");
                if (_sparkPrefab != null)
                {
                    var go = Instantiate(_sparkPrefab, transform);
                    go.transform.localPosition = Vector3.up * height * 0.35f;
                    go.transform.localScale = Vector3.one * Mathf.Clamp(height / 3f, 0.6f, 1.8f);
                    sparks = go.GetComponent<ParticleSystem>();
                }
                var lightGo = new GameObject("Stun Glow");
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = Vector3.up * height * 0.4f;
                glow = lightGo.AddComponent<Light>();
                glow.type = LightType.Point; glow.color = new Color(0.45f, 0.85f, 1f); glow.range = Mathf.Clamp(height * 1.5f, 3f, 7f);
                glow.shadows = LightShadows.None; glow.intensity = 0f;
            }
            if (sparks != null) { if (on) sparks.Play(true); else sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        }

        void OnDisable()
        {
            if (collapsed && animator != null) animator.speed = 1f;
            collapsed = holding = wasStunned = recovering = false;
            if (glow != null) glow.intensity = 0f;
        }
    }
}
