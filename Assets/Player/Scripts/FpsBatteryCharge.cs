/* [ 코드 설명 ] 직업 장비(1번 키)를 든 채 R(장전 키)을 2초 누르면 배터리 1개를 써서 장비를 충전합니다 (개편 2026-12-03).
   최대면 충전하지 않고, 배터리가 없으면 안내만 합니다. 온라인 힐러는 방장이 횟수를 늘린 뒤에 배터리를 뺍니다.
   FpsHealth.Awake가 모든 대원에 붙입니다. 진행 막대는 FpsHud가 Progress를 보고 그립니다. */
using UnityEngine;
namespace VoidLast.Player
{
    [DisallowMultipleComponent]
    public sealed class FpsBatteryCharge : MonoBehaviour
    {
        FpsInput input;
        FpsInventory inventory;
        FpsEquipment equipment;
        float elapsed, pendingSince;
        bool pending;
        uint requestId;

        public static float Seconds => GameBalance.Current.chargeSeconds;
        /// <summary>배터리로 충전을 마침 (내 대원). 5층 연습 안내(Floor5Intro)가 본다</summary>
        public static event System.Action<GameObject> Charged;
        /// <summary>충전 진행 (0~1)</summary>
        public float Progress => pending ? 1f : Mathf.Clamp01(elapsed / Seconds);
        public bool IsCharging => elapsed > 0f || pending;

        public static FpsBatteryCharge For(GameObject owner)
        {
            if (owner == null) return null;
            var c = owner.GetComponent<FpsBatteryCharge>();
            return c != null ? c : owner.AddComponent<FpsBatteryCharge>();
        }

        void Awake()
        {
            input = GetComponent<FpsInput>(); inventory = GetComponent<FpsInventory>(); equipment = GetComponent<FpsEquipment>();
        }

        /// <summary>직업 장비를 손에 들고 있음</summary>
        public bool EquipmentInHand => equipment != null && !equipment.IsSwitching && equipment.SelectedSlot == equipment.JobSlot;

        void Update()
        {
            if (inventory == null || inventory.IsNetworkProxy || input == null) return;
            if (pending)
            {
                if (!inventory.IsAlive || Time.realtimeSinceStartup - pendingSince > FpsInventory.BatteryResponseTimeout) pending = false;
                return;
            }
            bool held = input.isActiveAndEnabled && input.ReloadHeld && !FpsInput.Blocked && inventory.IsAlive && EquipmentInHand;
            if (!held) { elapsed = 0f; return; }
            if (inventory.Batteries <= 0)
            {
                if (input.Reload) LootFeedback.Show("배터리가 없습니다. 맵에서 배터리를 찾아 주십시오.");
                elapsed = 0f; return;
            }
            if (F1MissionDirector.MustKeepBattery)
            {
                if (input.Reload) LootFeedback.Show("팀에 남은 마지막 배터리입니다. 탈출선 해치를 열 때 써야 합니다.");
                elapsed = 0f; return;
            }
            if (!FpsBattery.CanRecharge(gameObject))
            {
                if (input.Reload) LootFeedback.Show("장비가 이미 가득 충전돼 있습니다.");
                elapsed = 0f; return;
            }
            elapsed += Time.deltaTime;
            if (elapsed < Seconds) return;
            elapsed = 0f;
            bool online = FpsBattery.UsesNetwork(gameObject);
            uint id = ++requestId;
            if (!FpsBattery.Recharge(gameObject, id)) { LootFeedback.Show("충전하지 못했습니다."); return; }
            if (online) { pending = true; pendingSince = Time.realtimeSinceStartup; return; }
            inventory.ConsumeBattery();
            PlayLog.ItemUsed(inventory, FarmingItemKind.Battery);
            LootFeedback.Show("배터리로 장비를 충전했습니다.");
            Charged?.Invoke(gameObject);
        }

        /// <summary>온라인 힐러: 방장의 충전 결과</summary>
        public void Complete(bool success, uint id)
        {
            if (!pending || id != requestId) return;
            pending = false;
            if (success) { inventory.ConsumeBattery(); PlayLog.ItemUsed(inventory, FarmingItemKind.Battery); Charged?.Invoke(gameObject); }
            LootFeedback.Show(success ? "배터리로 장비를 충전했습니다." : "충전하지 못했습니다. 배터리는 그대로입니다.");
        }
    }
}
