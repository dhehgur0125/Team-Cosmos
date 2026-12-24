using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoidLast.Player
{
    // Rewards retain the existing pickup registry IDs and mission activation gates.
    [DisallowMultipleComponent]
    public sealed class LootContainer : MonoBehaviour
    {
        public string containerId;
        public List<FpsWorldPickup> rewards = new List<FpsWorldPickup>();
        public bool searched;
        public FpsWorldPickup randomReward;
        [NonSerialized] public bool seedReady;
        bool randomAllowed;
        uint seedHash;
        public void SetSeed(int seed)
        {
            unchecked { uint h=(uint)seed; foreach(char c in containerId??name)h=(h^c)*16777619; seedHash=h; }
            randomAllowed=false;
            seedReady=true;
        }
        /// <summary>
        /// 층의 모든 상자에 같은 seed를 넣고, 무작위 보상(층마다 배터리 1개, 메뉴 Items/Make All Crates Openable)을 줄 상자 하나를 고른다 (2026-12-07).
        /// 같은 무작위 보상을 가진 상자들 가운데 seed 해시가 가장 작은 상자만 보상을 준다 → 모든 PC가 같은 상자를 고른다.
        /// </summary>
        public static void SeedAll(System.Collections.Generic.IEnumerable<LootContainer> boxes,int seed)
        {
            var best=new Dictionary<FpsWorldPickup,LootContainer>();
            foreach(var box in boxes)
            {
                if(box==null)continue;
                box.SetSeed(seed);
                var r=box.randomReward;if(r==null)continue;
                if(!best.TryGetValue(r,out var cur)||box.seedHash<cur.seedHash)best[r]=box;
            }
            foreach(var box in best.Values)box.randomAllowed=true;
        }
        public static event Action<LootContainer> Searched;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Searched = null;
        public FpsWorldPickup AvailableReward
        {
            get { foreach (var p in rewards) if (p != null && p.isActiveAndEnabled && !p.IsClaimed && FarmingItems.CanLootOnFloor(p.Item,gameObject.scene.name)) return p; return seedReady && randomAllowed && randomReward!=null && randomReward.isActiveAndEnabled && !randomReward.IsClaimed && FarmingItems.CanLootOnFloor(randomReward.Item,gameObject.scene.name) ? randomReward : null; }
        }
        public FpsWorldPickup MissionReward
        {
            get
            {
                foreach(var p in rewards)
                    if(p!=null && p.isActiveAndEnabled && !p.IsClaimed && FarmingItems.IsMissionItem(p.Item)) return p;
                return seedReady && randomAllowed && randomReward!=null && randomReward.isActiveAndEnabled &&
                    !randomReward.IsClaimed && FarmingItems.IsMissionItem(randomReward.Item) ? randomReward : null;
            }
        }
        /// <summary>이 물건이 실제로 이 상자에 들어 있는지 (무작위 보상은 seed로 뽑힌 상자만). 길 안내가 상자 위치를 가리킬 때 씀</summary>
        public bool Holds(FpsWorldPickup p) => p!=null && (rewards.Contains(p) || seedReady && randomAllowed && randomReward==p);
        public bool CanScan => seedReady && MissionReward != null;
        public bool TrySearch(FpsInventory inventory)
        {
            if (inventory == null || inventory.IsNetworkProxy || !inventory.IsAlive) return false;
            if (!seedReady) { LootFeedback.Show("상자 정보를 동기화하고 있습니다. 잠시 후 다시 시도해 주십시오."); return false; }
            if (inventory.IsFull) { LootFeedback.Show("인벤토리가 가득 찼습니다. 칸을 비우고 다시 상호작용해 주십시오."); return false; }
            var reward = AvailableReward;
            if (reward != null)
            {
                if (!reward.TryCollect(inventory)) { LootFeedback.Show("이 아이템을 더 들 수 없습니다. 인벤토리를 확인해 주십시오."); return false; }
                LootFeedback.Show(FarmingItems.HudLabel(reward.Item) + " 획득");
            }
            else LootFeedback.Show(searched ? "이미 수색한 빈 상자입니다." : "상자가 비어 있습니다.");
            if (!searched) { searched = true; GameSounds.PlayAt(GameSound.CrateOpen, transform.position); Searched?.Invoke(this); }
            return true;
        }
    }
}
