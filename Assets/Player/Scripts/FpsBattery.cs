/* [ 코드 설명 ] 배터리로 직업 장비를 충전하는 규칙 (개편 2026-12-03, 기획서 "학습형 추격 AI" > 배터리).
   전투 = 스턴 총 +6발(최대 없음, 계속 쌓임), 스캔 = 스캐너 +2회(최대 4), 힐러 = 구급상자 +1회(최대 4). 수치는 GameBalance.
   실제 충전(장비를 든 채 R 길게 2초)은 FpsBatteryCharge가 한다. 구급상자는 방장이 횟수를 관리하므로 온라인이면 방장에게 요청한다. */
using UnityEngine;
namespace VoidLast.Player
{
    public static class FpsBattery
    {
        static UniqueItemKind Job(GameObject owner) => FpsUniqueItem.For(owner).Kind;

        /// <summary>방장에게 요청해야 하는 충전인지 (온라인 힐러)</summary>
        public static bool UsesNetwork(GameObject owner)
        {
            if (Job(owner) != UniqueItemKind.Healer) return false;
            var net = owner.GetComponent<FpsMedicalKitNetwork>();
            return net != null && net.IsSpawned;
        }

        /// <summary>장비가 최대가 아니어서 충전할 수 있는지</summary>
        public static bool CanRecharge(GameObject owner, uint requestId = 0)
        {
            switch (Job(owner))
            {
                case UniqueItemKind.Stun: var gun = owner.GetComponent<FpsPistol>(); return gun != null && gun.Magazine < gun.Capacity;
                case UniqueItemKind.Scanner: var detector = owner.GetComponent<ItemDetector>(); return detector != null && detector.ScannerUsesRemaining < detector.ScannerMaxUses;
                case UniqueItemKind.Healer: var heal = owner.GetComponent<FpsMedicalKit>(); return heal != null && heal.RemainingUses < heal.MaximumUses;
                default: return false;
            }
        }

        /// <summary>충전한다. 온라인 힐러는 방장에게 요청만 하고 true (결과는 FpsBatteryCharge.Complete)</summary>
        public static bool Recharge(GameObject owner, uint requestId = 0)
        {
            if (!CanRecharge(owner)) return false;
            var b = GameBalance.Current;
            switch (Job(owner))
            {
                case UniqueItemKind.Stun: return owner.GetComponent<FpsPistol>().AddCharge(b.stunPerBattery);
                case UniqueItemKind.Scanner: return owner.GetComponent<ItemDetector>().AddScannerUses(b.scanPerBattery);
                case UniqueItemKind.Healer:
                    var net = owner.GetComponent<FpsMedicalKitNetwork>();
                    return net != null && net.IsSpawned ? net.RequestBatteryRecharge(requestId) : owner.GetComponent<FpsMedicalKit>().AddUsesOffline(b.healPerBattery);
                default: return false;
            }
        }
    }
}
