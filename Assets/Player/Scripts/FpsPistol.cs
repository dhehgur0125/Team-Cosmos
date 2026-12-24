/* [ 코드 설명 ] 권총의 반자동 히트스캔·탄약을 관리합니다. 실제 명중한 피해 수신 대상에만 피해와 공격자를 전달하며 네트워크 처리는 하지 않습니다.
   개편(2026-12-03): 전투 직업의 스턴 총. 탄은 GameBalance(시작 6·최대 없음, 배터리 1개 +6. 12-07), 재장전 없음(R = 배터리 충전, FpsBatteryCharge),
   한 발 쏘면 2초 충전(소리가 나는 동안 못 쏨, 2026-12-25)·사거리 25m·조준(우클릭)을 마치면 퍼짐 없음, 조준하지 않으면 5m 밖에서 빗나가기 시작(2026-12-25), 동료(대원)는 맞지 않고 통과. 몬스터는 맞으면 스턴(MonsterHealth). */
using System;
using UnityEngine;

namespace VoidLast.Player
{
    [DefaultExecutionOrder(-75)]
    public sealed class FpsPistol : MonoBehaviour
    {
        [SerializeField] Camera viewCamera;
        [SerializeField] FpsBulletMark bulletMarkPrefab;
        [SerializeField, Min(1)] int magazineCapacity = 10;
        [SerializeField, Min(0)] int startingMagazine = 10;
        [SerializeField, Min(0)] int startingReserve = 30;
        [SerializeField, Min(0.01f)] float shotInterval = 0.18f;
        [SerializeField, Min(1)] float range = 100;
        [SerializeField, Min(0)] float damage = 30;
        [SerializeField, Min(0.1f)] float reloadDuration = 1.5f;
        [Tooltip("사격 소리가 몬스터에게 들리는 반경(m, 같은 층만)")]
        [SerializeField, Min(0)] float noiseRadius = 18;
        [Header("탄 퍼짐(도, 원뿔 반각). 점프 > 이동 > 서있기 > 앉아 이동 > 앉기")]
        [SerializeField, Min(0)] float jumpSpread = 10f;
        [SerializeField, Min(0)] float moveSpread = 7f;
        [SerializeField, Min(0)] float standSpread = 4.5f;
        [SerializeField, Min(0)] float crouchMoveSpread = 3.5f;
        [SerializeField, Min(0)] float crouchSpread = 2.5f;
        [Tooltip("조준(ADS) 시 퍼짐 배율")]
        [SerializeField, Range(0, 1)] float aimSpreadMultiplier = 0.35f;
        FpsInput input;
        FpsEquipment equipment;
        FpsMotor motor;
        FpsWeaponView view;
        float nextShot, reloadElapsed;
        public int Magazine { get; private set; }
        public int Reserve { get; private set; }
        public bool IsReloading { get; private set; }
        /// <summary>스턴 총 최대 탄 수</summary>
        public int Capacity => magazineCapacity;
        /// <summary>최대 탄이 없음 (GameBalance.stunMax 0). 화면에는 남은 발 수만 보인다</summary>
        public bool Unlimited => magazineCapacity >= UnlimitedCapacity;
        const int UnlimitedCapacity = 9999;
        public float ReloadProgress => IsReloading ? Mathf.Clamp01(reloadElapsed / reloadDuration) : 0;
        public float ReloadDuration => reloadDuration;
        public float ShotInterval => shotInterval;
        public float Damage => damage;
        public bool HasLastHit { get; private set; }
        public RaycastHit LastHit { get; private set; }
        public event Action Changed;
        public event Action Shot;
        public event Action<RaycastHit> Hit;
        bool Equipped => equipment.SelectedSlot == FpsEquipment.EquipmentSlot.Pistol && !motor.IsDead && !equipment.IsSwitching;
        /// <summary>현재 자세·이동 상태의 탄 퍼짐 반각(도).</summary>
        public float CurrentSpread
        {
            get
            {
                bool moving = motor.LocalVelocity.sqrMagnitude > 0.04f;
                float spread = motor.IsAirborne ? jumpSpread : motor.IsCrouching ? (moving ? crouchMoveSpread : crouchSpread) : moving ? moveSpread : standSpread;
                return Mathf.Lerp(spread, spread * aimSpreadMultiplier, view.AimBlend);   // 총이 눈앞으로 올라온 만큼 모인다 (우클릭과 동시에 쏘면 아직 퍼짐)
            }
        }
        void Awake()
        {
            input = GetComponent<FpsInput>(); equipment = GetComponent<FpsEquipment>(); motor = GetComponent<FpsMotor>(); view = GetComponent<FpsWeaponView>();
            // 스턴 총 수치 (프리팹 값 대신 GameBalance)
            var b = GameBalance.Current;
            // stunMax 0 = 최대 없음 (배터리를 넣는 만큼 계속 쌓임)
            magazineCapacity = b.stunMax > 0 ? b.stunMax : UnlimitedCapacity; startingMagazine = b.stunStart; startingReserve = 0;
            shotInterval = b.stunShotInterval; range = b.stunRange; aimSpreadMultiplier = 0;
            reloadDuration = Mathf.Max(0.1f, reloadDuration);
            Magazine = Mathf.Clamp(startingMagazine, 0, magazineCapacity); Reserve = 0;
        }
        void OnEnable() => equipment.SlotChanged += CancelReload;
        void OnDisable() { equipment.SlotChanged -= CancelReload; CancelReload(); }
        void Update()
        {
            TickReload(Time.deltaTime);
            if (input.Attack) TryFire(); // Press edge only; AttackHeld never fires the pistol.
        }
        /// <summary>멀티플레이 복제본: 주인이 쏜 순간 총구 화염만 재생한다 (판정은 주인 클라이언트에서).</summary>
        public void PlayNetworkShot() { VoidLast.Monster.AdaptiveChaseDirector.RecordShot(); Shot?.Invoke(); }
        public bool TryFire()
        {
            if (!Equipped || IsReloading || !view.IsEquipped || Magazine <= 0 || Time.time < nextShot || viewCamera == null) return false;
            Magazine--; nextShot = Time.time + Mathf.Max(0.01f, shotInterval); HasLastHit = false;
            var ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            float spread = CurrentSpread;
            if (spread > 0)
            {
                // Random point inside the cone's cross-section, evenly distributed.
                Vector2 offset = UnityEngine.Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
                var t = viewCamera.transform;
                ray.direction = (t.forward + t.right * offset.x + t.up * offset.y).normalized;
            }
            var hits = Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                if (hit.collider.GetComponent<FpsDroppedMagazine>() != null) continue; // Cosmetic debris cannot intercept a gameplay shot.
                if (hit.collider.transform.IsChildOf(transform) || hit.distance >= nearest) continue;
                if (hit.collider.GetComponentInParent<FpsHealth>() != null) continue;   // 동료는 맞지 않고 통과
                LastHit = hit; nearest = hit.distance; HasLastHit = true;
            }
            if (HasLastHit)
            {
                var damageTarget = LastHit.collider.GetComponentInParent<IFpsDamageTarget>();
                damageTarget?.TakeHit(damage, gameObject, LastHit.point);
                Hit?.Invoke(LastHit);
                // Surface marks belong to scenery, not damage receivers or player characters.
                if (bulletMarkPrefab != null && damageTarget == null && LastHit.collider.GetComponentInParent<FpsHealth>() == null) FpsBulletMark.Spawn(bulletMarkPrefab, LastHit);
            }
            VoidLast.Monster.AdaptiveChaseDirector.RecordShot();
            Shot?.Invoke();
            VoidLast.Monster.GunNoise.Emit(transform.position, noiseRadius);
            Changed?.Invoke(); return true;
        }
        /// <summary>층 이동 후: 이전 층의 탄약을 그대로 이어받는다</summary>
        public void RestoreAmmo(int magazine, int reserve)
        {
            Magazine = Mathf.Clamp(magazine, 0, magazineCapacity); Reserve = 0; // old tickets cannot restore retired reserve ammo
            IsReloading = false; reloadElapsed = 0; Changed?.Invoke();
        }
        /// <summary>배터리 충전: 탄을 더한다 (최대가 있으면 최대까지, 없으면 계속 쌓임)</summary>
        public bool AddCharge(int rounds)
        {
            if (rounds <= 0 || Magazine >= magazineCapacity) return false;
            Magazine = Mathf.Min(magazineCapacity, Magazine + rounds); Changed?.Invoke(); return true;
        }
        /// <summary>탄약 팩: 예비 탄약을 늘린다</summary>
        public void AddReserve(int rounds)
        {
            // Compatibility entry point for old prefabs/tests; equipment now uses AddCharge.
            Reserve = 0;
        }
        // Keep API names for old presentation components; R is exclusively battery charging.
        public bool TryReload() => false;
        public void TickReload(float deltaTime) { }
        public void CancelReload()
        {
            if (!IsReloading) return;
            IsReloading = false; reloadElapsed = 0; Changed?.Invoke();
        }
    }
}
