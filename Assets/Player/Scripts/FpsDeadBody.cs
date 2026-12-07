/* [ 코드 설명 ] 죽은 대원의 몸 숨기기 (2026-12-07, 고치가 있으니 시체는 남기지 않음). FpsHealth.Awake가 모든 대원에 붙인다.
   - HP가 0이 되면 쓰러지는 동작을 보여 주고 1.5초 뒤 몸(모델·헬멧 손전등·그림자 등 모든 Renderer)을 숨기고 몸 충돌을 끈다.
     HP는 모든 PC에 동기화되므로(복제본은 ApplyNetworkHealth) 각 PC가 스스로 숨긴다.
   - 처음부터 죽은 상태로 나타나면(층 이동·다시 참가) 바로 숨긴다.
   - 고치에서 구출되면(HP > 0) 숨긴 것만 되돌린다.
   - 내 대원의 CharacterController는 건드리지 않는다(움직임 코드가 씀). 다른 PC에서는 복제본의 충돌을 꺼서 시체에 걸리거나 총알이 막히지 않게 한다.
   Renderer는 enabled 대신 forceRenderingOff를 쓴다: 장비 보이기 코드가 enabled를 계속 바꾸고, FpsLocalVisibility·FpsHiding도 이전 값을 지켜 준다. */
using System.Collections.Generic;
using UnityEngine;

namespace VoidLast.Player
{
    [DisallowMultipleComponent]
    public sealed class FpsDeadBody : MonoBehaviour
    {
        public const float HideDelay = 1.5f;

        FpsHealth _health;
        FpsMotor _motor;
        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Collider> _colliders = new List<Collider>();
        bool _hidden, _seenAlive;
        float _deadSince = -1f, _nextRescan;

        /// <summary>몸을 숨기고 있는지 (시험·확인용)</summary>
        public bool Hidden => _hidden;

        void Awake()
        {
            _health = GetComponent<FpsHealth>();
            _motor = GetComponent<FpsMotor>();
        }

        void OnDisable() { if (_hidden) Show(); _deadSince = -1f; }

        void LateUpdate()
        {
            if (_health == null) return;
            if (!_health.IsDead)
            {
                _seenAlive = true;
                _deadSince = -1f;
                if (_hidden) Show();
                return;
            }
            if (_deadSince < 0f) _deadSince = Time.time;
            if (!_hidden)
            {
                // 살아 있는 모습을 본 적이 없으면(죽은 채로 도착·다시 참가) 쓰러지는 동작 없이 바로
                if (!_seenAlive || Time.time - _deadSince >= HideDelay) Hide();
                return;
            }
            // 숨긴 뒤 새로 생긴 부품(손에 든 물건 모습 등)도 숨긴다
            if (Time.time >= _nextRescan) { _nextRescan = Time.time + 0.5f; Collect(); }
        }

        void Hide()
        {
            _hidden = true;
            _renderers.Clear();
            _colliders.Clear();
            Collect();
        }

        void Collect()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; _renderers.Add(r); }
            bool proxy = _motor != null && _motor.IsNetworkProxy;
            foreach (var c in GetComponentsInChildren<Collider>(true))
            {
                if (c == null || !c.enabled) continue;
                if (c is CharacterController && !proxy) continue;   // 내 대원 이동용은 그대로
                c.enabled = false;
                _colliders.Add(c);
            }
        }

        void Show()
        {
            _hidden = false;
            foreach (var r in _renderers) if (r != null) r.forceRenderingOff = false;
            foreach (var c in _colliders) if (c != null) c.enabled = true;
            _renderers.Clear();
            _colliders.Clear();
        }
    }
}
