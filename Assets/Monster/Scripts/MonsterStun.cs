/*
[ 코드 설명 ]
1. 몬스터 AI 5종이 공유하는 스턴 종료 시간만 관리합니다.
2. 피해 없이 현재 공격을 취소하고 AI의 스턴 상태로 진입합니다. 중복 적용은 종료 시간만 연장하며 사망한 몬스터는 회복시키지 않습니다.
3. 스턴 저항: 스턴이 끝난 뒤 GameBalance.stunResistSeconds 동안은 Resisting이 true입니다.
   총에 맞아 생기는 스턴(MonsterHitReaction)은 이때 다시 걸지 않고 잠깐 느려지기만 합니다. (총으로 계속 묶어 둘 수 없게)
*/
using UnityEngine;

namespace VoidLast.Monster
{
    [DisallowMultipleComponent, RequireComponent(typeof(MonsterHealth))]
    public sealed class MonsterStun : MonoBehaviour
    {
        MonsterHealth health;
        float endsAt;
        public bool IsStunned => isActiveAndEnabled && health != null && !health.IsDead && Time.time < endsAt;
        public float Remaining => IsStunned ? endsAt - Time.time : 0;
        /// <summary>스턴이 끝난 뒤 저항 시간 안인가 (이때 맞으면 멈추지 않고 느려지기만 한다)</summary>
        public bool Resisting => !IsStunned && endsAt > 0 && Time.time < endsAt + GameBalance.Current.stunResistSeconds;
        /// <summary>이 몬스터가 스턴에 걸린 횟수 (추격 기록·시험용)</summary>
        public int Count { get; private set; }
        void Awake()
        {
            health = GetComponent<MonsterHealth>();
            if (GetComponent<MonsterStunVisual>() == null) gameObject.AddComponent<MonsterStunVisual>();   // 기절 연출 (모든 대원 화면)
        }
        void OnDisable() => endsAt = 0;
        public bool Apply(float duration)
        {
            if (!isActiveAndEnabled || health.IsDead || health.NetworkHitRedirect != null || duration <= 0 || !float.IsFinite(duration)) return false;
            bool wasStunned = IsStunned;
            endsAt = Mathf.Max(endsAt, Time.time + duration);
            if (wasStunned) return true;
            Count++;
            GetComponent<MonsterChase>()?.OnStunned();
            GetComponent<MonsterMelee>()?.Cancel();
            GetComponent<EyedMonsterAI>()?.BeginStun(this);
            GetComponent<SmallMonsterAI>()?.BeginStun(this);
            GetComponent<BlindMonsterAI>()?.BeginStun(this);
            GetComponent<BlindLargeMonsterAI>()?.BeginStun(this);
            GetComponent<FrogMonsterAI>()?.BeginStun(this);
            return true;
        }
    }
}
