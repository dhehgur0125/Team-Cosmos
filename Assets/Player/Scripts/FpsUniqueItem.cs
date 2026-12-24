/* [ 코드 설명 ] 대원의 직업(전투·스캔·힐러)을 기억하고, 1번 키(직업 장비 칸)에서 무엇을 꺼낼지 알려 줍니다.
   - 개편(2026-12-03, 기획서 "학습형 추격 AI"): 고유 아이템 → 직업. 전투 = 스턴 총(권총 칸), 스캔 = 스캐너, 힐러 = 구급상자(3번 칸 = Item 슬롯).
     정원: 전투 2 · 스캔 1 · 힐러 1. 무전·빛 방출기는 고를 수 없음(무전은 모든 대원 기본 기능). 번호는 예전 그대로(Stun = 전투).
   - 멀티플레이: 대기실에서 고른 값(UniqueItems.LocalChoice)을 내 대원이 네트워크로 알리고(FpsNetworkPlayer), 다른 대원 화면의 복제본도 같은 값을 받습니다.
   - 혼자 시험(층 씬 바로 Play): 고른 값이 없으면 예전처럼 구급상자가 켜져 있으면 힐러, 꺼져 있으면 스턴. Inspector의 kind로 바꿔 시험할 수 있습니다.
   - 아이템 효과는 각 컴포넌트(FpsMedicalKit, FpsFlashEmitter, FpsScannerItem, FpsRadioView, InGameVoiceChat)가 이 값을 보고 켜고 끕니다. */
using System;
using UnityEngine;

namespace VoidLast.Player
{
    // 네트워크로 번호가 오가므로 새 종류는 맨 뒤에만 추가한다
    public enum UniqueItemKind : byte { None, Scanner, Radio, Healer, Stun }

    /// <summary>고유 아이템 이름·대기실 선택값</summary>
    public static class UniqueItems
    {
        public static readonly UniqueItemKind[] Selectable = { UniqueItemKind.Stun, UniqueItemKind.Scanner, UniqueItemKind.Healer };

        /// <summary>직업 정원 (전투 2, 나머지 1)</summary>
        public static int Capacity(UniqueItemKind kind) => kind == UniqueItemKind.Stun ? 2 : kind == UniqueItemKind.Scanner || kind == UniqueItemKind.Healer ? 1 : 0;

        /// <summary>대기실에서 내가 고른 고유 아이템 (씬이 바뀌어도 남음)</summary>
        public static UniqueItemKind LocalChoice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => LocalChoice = UniqueItemKind.None;

        public static string DisplayName(UniqueItemKind kind)
        {
            switch (kind)
            {
                case UniqueItemKind.Scanner: return "스캔";
                case UniqueItemKind.Radio: return "무전";
                case UniqueItemKind.Healer: return "힐러";
                case UniqueItemKind.Stun: return "전투";
                default: return "없음";
            }
        }

        public static string Description(UniqueItemKind kind)
        {
            switch (kind)
            {
                case UniqueItemKind.Scanner: return "스캐너: 지도(" + GameKeys.Label(GameAction.Map) + ")에 다음 목표·동료·근처 몬스터 표시 (스캔 소리에 몬스터가 몰려옴)";
                case UniqueItemKind.Radio: return "";
                case UniqueItemKind.Healer: return "구급상자: 나와 동료 체력 회복 (유일한 회복 수단)";
                case UniqueItemKind.Stun: return "스턴 총: 맞은 몬스터가 잠깐 멈춤 (총소리에 몬스터가 몰려옴)";
                default: return "";
            }
        }

        /// <summary>대기실 세션에 저장하는 글자</summary>
        public static string Code(UniqueItemKind kind)
        {
            switch (kind)
            {
                case UniqueItemKind.Scanner: return "scan";
                case UniqueItemKind.Radio: return "radio";
                case UniqueItemKind.Healer: return "heal";
                case UniqueItemKind.Stun: return "stun";
                default: return "";
            }
        }

        public static UniqueItemKind Parse(string code)
        {
            foreach (var kind in Selectable) if (Code(kind) == code) return kind;
            return UniqueItemKind.None;
        }
    }

    [DisallowMultipleComponent]
    public sealed class FpsUniqueItem : MonoBehaviour
    {
        [Tooltip("혼자 시험할 때 쓸 직업 (Stun = 전투). None이면 전투. 멀티플레이에서는 대기실에서 고른 값으로 바뀝니다.")]
        [SerializeField] UniqueItemKind kind = UniqueItemKind.None;
        bool assigned;
        FpsEquipment equipment;
        FpsInventory inventory;
        FpsMedicalKit medicalKit;
        FpsFlashEmitter flashEmitter;
        bool cached;

        public event Action Changed;

        /// <summary>이 대원의 고유 아이템</summary>
        public UniqueItemKind Kind
        {
            get
            {
                if (assigned || kind != UniqueItemKind.None) return kind;
                return UniqueItemKind.Stun;   // 혼자 시험: 고른 값이 없으면 전투
            }
        }

        /// <summary>대기실 선택값 또는 네트워크로 받은 값을 적용한다 (None이면 3번 칸이 비어 있음)</summary>
        public void Assign(UniqueItemKind value)
        {
            bool changed = !assigned || kind != value;
            assigned = true; kind = value;
            if (changed) Changed?.Invoke();
        }

        /// <summary>3번 칸을 들고 있고 살아 있는지</summary>
        public bool SlotSelected
        {
            get
            {
                Cache();
                return equipment != null && equipment.SelectedSlot == FpsEquipment.EquipmentSlot.Item && (inventory == null || inventory.IsAlive);
            }
        }

        public bool Has(UniqueItemKind value) => value != UniqueItemKind.None && Kind == value;
        /// <summary>전투 직업 (스턴 총)</summary>
        public bool IsCombat => Kind == UniqueItemKind.Stun;
        /// <summary>1번 키로 꺼내는 직업 장비 칸: 전투 = 권총 칸, 스캔·힐러 = Item 칸</summary>
        public FpsEquipment.EquipmentSlot JobSlot => IsCombat ? FpsEquipment.EquipmentSlot.Pistol : FpsEquipment.EquipmentSlot.Item;
        /// <summary>3번 칸에서 이 고유 아이템을 손에 들고 있는지</summary>
        public bool InHand(UniqueItemKind value) => Has(value) && SlotSelected && value != UniqueItemKind.Stun;

        void Cache()
        {
            if (cached) return;
            cached = true;
            equipment = GetComponent<FpsEquipment>(); inventory = GetComponent<FpsInventory>();
            medicalKit = GetComponent<FpsMedicalKit>(); flashEmitter = GetComponent<FpsFlashEmitter>();
        }

        /// <summary>3인칭 팔 자세용: 3번 칸에서 무전기·스캐너처럼 오른손에 드는 고유 아이템을 들고 있는지</summary>
        public static bool HoldsHandItem(FpsInventory inventory)
        {
            if (inventory == null) return false;
            var unique = inventory.GetComponent<FpsUniqueItem>();
            return unique != null && unique.InHand(UniqueItemKind.Scanner);
        }

        /// <summary>대원에게서 찾고, 없으면 붙인다 (프리팹을 고치지 않아도 되도록)</summary>
        public static FpsUniqueItem For(GameObject owner)
        {
            if (owner == null) return null;
            var unique = owner.GetComponent<FpsUniqueItem>();
            return unique != null ? unique : owner.AddComponent<FpsUniqueItem>();
        }
    }
}
