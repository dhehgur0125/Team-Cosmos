/* [ 코드 설명 ] 몬스터 소리: 돌아다님 · 발견(추격) · 공격 · 기절. MonsterHealth.Awake가 모든 몬스터에 붙입니다.
   몬스터 상태(State)는 다른 대원 화면에도 동기화되므로, 각자 자기 화면에서 상태를 보고 소리를 냅니다 (따로 보내는 것 없음).
   대형 둘은 실제로 움직인 거리마다 쿵, 촉수형은 움직이거나 더듬는 동안 질척이는 소리를 냅니다. 개구리형 경고음은 FrogMonsterAI.PlayWarn이 냅니다. */
using UnityEngine;

namespace VoidLast.Monster
{
    [DisallowMultipleComponent]
    public sealed class MonsterSounds : MonoBehaviour
    {
        enum Act { Roam, Search, Alert, Attack, Hidden, Stunned, Quiet }

        const float BlindLargeStride = 1.15f, EyedLargeStride = 1.5f;

        BlindMonsterAI _tentacle; BlindLargeMonsterAI _blindLarge; EyedMonsterAI _eyed; FrogMonsterAI _frog;
        MonsterHealth _health;
        GameSoundLoop _stun, _breath;
        Vector3 _last;
        float _walked, _speed, _nextSlime, _nextAlert, _nextAttack;
        Act _act;

        void Awake()
        {
            _tentacle = GetComponent<BlindMonsterAI>(); _blindLarge = GetComponent<BlindLargeMonsterAI>();
            _eyed = GetComponent<EyedMonsterAI>(); _frog = GetComponent<FrogMonsterAI>(); _health = GetComponent<MonsterHealth>();
        }

        void OnEnable() { _last = transform.position; _act = Current(); }

        Act Current()
        {
            if (_health != null && _health.IsDead) return Act.Quiet;
            if (_tentacle != null)
                switch (_tentacle.State)
                {
                    case BlindMonsterAI.Mode.Approach: return Act.Alert;
                    case BlindMonsterAI.Mode.Grope: return Act.Search;
                    case BlindMonsterAI.Mode.Strike: return Act.Attack;
                    case BlindMonsterAI.Mode.Stunned: return Act.Stunned;
                    case BlindMonsterAI.Mode.Dead: return Act.Quiet;
                    default: return Act.Roam;
                }
            if (_blindLarge != null)
                switch (_blindLarge.State)
                {
                    case BlindLargeMonsterAI.Mode.Investigate: return Act.Alert;
                    case BlindLargeMonsterAI.Mode.Search: return Act.Search;
                    case BlindLargeMonsterAI.Mode.Strike: return Act.Attack;
                    case BlindLargeMonsterAI.Mode.Stunned: return Act.Stunned;
                    case BlindLargeMonsterAI.Mode.Dead: return Act.Quiet;
                    default: return Act.Roam;
                }
            if (_eyed != null)
                switch (_eyed.State)
                {
                    case EyedMonsterAI.Mode.Chase: return Act.Alert;
                    case EyedMonsterAI.Mode.Attack: return Act.Attack;
                    case EyedMonsterAI.Mode.Investigate: case EyedMonsterAI.Mode.Search: return Act.Search;
                    case EyedMonsterAI.Mode.Stunned: return Act.Stunned;
                    case EyedMonsterAI.Mode.Dead: return Act.Quiet;
                    default: return Act.Roam;
                }
            if (_frog != null)
                switch (_frog.State)
                {
                    case FrogMonsterAI.Mode.Ambush: return Act.Hidden;
                    case FrogMonsterAI.Mode.Jump: case FrogMonsterAI.Mode.Attack: return Act.Attack;
                    case FrogMonsterAI.Mode.Stunned: return Act.Stunned;
                    default: return Act.Quiet;   // 경고음은 PlayWarn
                }
            return Act.Quiet;
        }

        void Update()
        {
            var act = Current();
            if (act != _act)
            {
                var before = _act;
                _act = act;
                if (act == Act.Attack) PlayAttack();
                // 이미 쫓던 중(공격·기절 뒤 다시 추격)이면 발견 소리를 또 내지 않는다
                else if (act == Act.Alert && before != Act.Attack && before != Act.Stunned) PlayAlert();
            }

            if (act == Act.Stunned && _stun == null) _stun = GameSounds.Loop(GameSound.MonsterStunned, transform);
            if (_stun != null) _stun.On = act == Act.Stunned;
            if (act == Act.Hidden && _breath == null) { _breath = GameSounds.Loop(GameSound.FrogBreath, transform); _breath.FadeSeconds = 2f; }
            if (_breath != null) { _breath.On = act == Act.Hidden; if (!_breath.On) _breath.FadeSeconds = 0.15f; else _breath.FadeSeconds = 2f; }

            Move(act);
        }

        void Move(Act act)
        {
            Vector3 delta = transform.position - _last; delta.y = 0f;
            _last = transform.position;
            float distance = delta.magnitude;
            if (distance > 2f || Time.deltaTime <= 0f) return;   // 순간이동
            _speed = Mathf.Lerp(_speed, distance / Time.deltaTime, 1f - Mathf.Exp(-8f * Time.deltaTime));
            if (act == Act.Stunned || act == Act.Quiet || act == Act.Hidden) { _walked = 0f; return; }

            if (_tentacle != null)
            {
                if (Time.time < _nextSlime || _speed < 0.2f && act != Act.Search) return;
                _nextSlime = Time.time + (act == Act.Alert ? Random.Range(0.9f, 1.4f) : Random.Range(1.8f, 3.2f));
                GameSounds.PlayAt(GameSound.TentacleMove, transform.position, act == Act.Alert ? 1f : 0.75f, transform);
                return;
            }
            float stride = _blindLarge != null ? BlindLargeStride : EyedLargeStride;
            _walked += distance;
            if (_walked < stride) return;
            _walked = 0f;
            GameSounds.PlayAt(_blindLarge != null ? GameSound.BlindLargeStep : GameSound.EyedLargeStep, transform.position, act == Act.Alert ? 1f : 0.7f);
        }

        void PlayAlert()
        {
            if (Time.time < _nextAlert) return;
            _nextAlert = Time.time + (_blindLarge != null ? 20f : 8f);   // 눈 없는 대형은 층의 모든 소리에 반응하므로 드물게
            if (_tentacle != null) GameSounds.PlayAt(GameSound.TentacleAlert, transform.position, 1f, transform);
            else if (_blindLarge != null) GameSounds.PlayAt(GameSound.BlindLargeAlert, transform.position, 1f, transform);
            else if (_eyed != null) GameSounds.PlayAt(GameSound.EyedLargeAlert, transform.position, 1f, transform);
        }

        /// <summary>공격 소리 (캐비닛에서 끌어낼 때도 쓴다)</summary>
        public void PlayAttack()
        {
            if (Time.time < _nextAttack) return;
            _nextAttack = Time.time + 0.7f;
            var sound = _tentacle != null ? GameSound.TentacleAttack : _blindLarge != null ? GameSound.BlindLargeAttack
                : _frog != null ? GameSound.FrogAttack : GameSound.EyedLargeAttack;
            GameSounds.PlayAt(sound, transform.position, 1f, transform);
        }

        /// <summary>그 자리에서 가장 가까운 몬스터 (4m 안)</summary>
        public static MonsterSounds Nearest(Vector3 position)
        {
            MonsterSounds best = null; float nearest = 16f;
            foreach (var m in FindObjectsByType<MonsterSounds>(FindObjectsSortMode.None))
            {
                float d = (m.transform.position - position).sqrMagnitude;
                if (d < nearest) { nearest = d; best = m; }
            }
            return best;
        }
    }
}
