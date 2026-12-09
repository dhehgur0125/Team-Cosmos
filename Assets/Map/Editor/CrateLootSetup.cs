// [ 코드 설명 ] 층 씬의 상자를 모두 열 수 있게 만든다 (2026-12-07, 플레이테스트 수정 기획 8번).
//  - 상자처럼 생긴 소품(Crate·P_Crate·SM_Crate·CrateCyl·DentedCase·SM_Case·Food_Box)에 LootContainer를 붙인다 (F 길게 = 수색).
//    화물 컨테이너(Container·Cargo)·우주선 바깥(Exterior)·의료 벽 상자·전기 상자·파티클은 열리지 않는다.
//    손이 닿는 것만: 상자 밑면이 바닥에서 1.5m 아래이고, 근처(상자 크기 + 1.5m)에 걸을 수 있는 바닥(NavMesh)이 있는 것.
//    상자 여러 개가 한 프리팹으로 쌓여 있으면 그 묶음 하나가 상자 하나 (바깥쪽 것만).
//  - 예전 무작위 보상(탄알집·주사기·지도)과 지도 아이템을 지운다.
//  - 배터리는 메뉴 6f 표 그대로 다시 놓고(FarmingItemsSetup), 6m 안에 상자가 있으면 그 상자 안에 넣는다.
//  - 층마다 무작위 상자 하나에 배터리 1개 더 (Random Crate Battery, 모든 상자의 randomReward. 어느 상자인지는 게임마다 seed로 정해지고
//    모든 PC가 같은 상자를 고른다 — LootContainer.SeedAll).
//  - 원래 있던 상자(2층 임무 물건이 든 상자)의 containerId·보상은 그대로 둔다.
// 메뉴 Tools/VOID LAST/Items/Make All Crates Openable (Floors). 메뉴 9(FloorSceneBuilder)에서도 층마다 실행된다.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Player;

namespace VoidLast.MapTools
{
    public static class CrateLootSetup
    {
        public const string RandomBatteryName = "Random Crate Battery";
        const string RootName = "Crate Loot";
        const string BatteryPrefabPath = "Assets/Resources/FarmingItems/Battery.prefab";
        const float MaxBottomAboveFloor = 1.5f;

        static readonly string[] CrateWords = { "crate", "dentedcase", "sm_case", "food_box" };
        static readonly string[] NeverWords = { "container", "cargo", "exterior", "particle", "medic", "powerbox", "cockpit" };

        [MenuItem("Tools/VOID LAST/Items/Make All Crates Openable (Floors)")]
        public static void RunAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[CrateLoot] play 중에는 실행할 수 없음"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new List<string>();
            for (int floor = 5; floor >= 1; floor--)
            {
                var scene = EditorSceneManager.OpenScene(FloorSceneBuilder.ScenePath(floor), OpenSceneMode.Single);
                log.Add(scene.name + ": " + BuildInOpenScene(floor));
                StairDoorSetup.SaveWithNetworkHashes(scene);
            }
            Debug.Log("[CrateLoot] " + string.Join(" | ", log));
        }

        static string NameOf(GameObject go)
        {
            var src = PrefabUtility.GetCorrespondingObjectFromSource(go);
            return (src != null ? src.name : go.name).ToLowerInvariant();
        }

        static bool IsCrate(GameObject go)
        {
            string a = NameOf(go), b = go.name.ToLowerInvariant();
            if (NeverWords.Any(w => a.Contains(w) || b.Contains(w))) return false;
            return CrateWords.Any(w => a.Contains(w) || b.Contains(w));
        }

        static bool UnderExcluded(Transform t)
        {
            for (var p = t.parent; p != null; p = p.parent)
            {
                // 정리용 묶음(F2_Cargo 같은 빈 부모)은 보지 않고, 소품(프리팹)만 본다: 컨테이너·우주선 바깥 소품 안의 상자는 열리지 않음
                if (PrefabUtility.IsAnyPrefabInstanceRoot(p.gameObject))
                {
                    string n = p.name.ToLowerInvariant(), s = NameOf(p.gameObject);
                    if (NeverWords.Any(w => n.Contains(w) || s.Contains(w))) return true;
                }
                if (IsCrate(p.gameObject)) return true;   // 바깥쪽 상자 묶음이 맡는다
            }
            return false;
        }

        static string Hierarchy(Transform t) => (t.parent != null ? Hierarchy(t.parent) + "/" : "") + t.name + "[" + t.GetSiblingIndex() + "]";

        /// <summary>지금 열려 있는 층 씬의 상자를 정리한다. 저장은 하지 않음</summary>
        public static string BuildInOpenScene(int floor)
        {
            var scene = EditorSceneManager.GetActiveScene();
            float floorY = (floor - 1) * 8f;
            Physics.SyncTransforms();

            // 1) 지도 아이템, 예전 무작위 보상(탄알집·주사기·지도) 지우기
            int removedOld = 0;
            var boxesBefore = Object.FindObjectsByType<LootContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var c in boxesBefore)
            {
                var r = c.randomReward;
                if (r != null && !r.name.StartsWith(RandomBatteryName) && r.Item != FarmingItemKind.Battery && !FarmingItems.IsMissionItem(r.Item))
                { Object.DestroyImmediate(r.gameObject); removedOld++; }
                if (c.randomReward == null || !c.randomReward.name.StartsWith(RandomBatteryName)) c.randomReward = null;
                c.rewards.RemoveAll(p => p == null || FarmingItems.IsMap(p.Item));
                EditorUtility.SetDirty(c);
            }
            foreach (var p in Object.FindObjectsByType<FpsWorldPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (p == null || PrefabUtility.IsPartOfPrefabAsset(p) || !FarmingItems.IsMap(p.Item)) continue;
                var root = PrefabUtility.GetOutermostPrefabInstanceRoot(p.gameObject);
                Object.DestroyImmediate(root != null && root.GetComponent<FpsWorldPickup>() != null ? root : p.gameObject);
                removedOld++;
            }
            var oldRoot = GameObject.Find(RootName);
            if (oldRoot != null) Object.DestroyImmediate(oldRoot);

            // 2) 상자 찾기
            bool hasNavMesh = NavMesh.CalculateTriangulation().vertices.Length > 0;
            int added = 0, kept = 0, high = 0, away = 0;
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            foreach (var t in all)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                var go = t.gameObject;
                if (go.GetComponent<LootContainer>() != null) { kept++; continue; }
                if (!IsCrate(go) || UnderExcluded(t)) continue;
                if (go.GetComponentInParent<FpsWorldPickup>() != null || go.GetComponentInParent<FpsInventory>() != null) continue;
                var renderers = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
                if (renderers.Length == 0) continue;
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                if (bounds.size.y < 0.15f || bounds.size.x * bounds.size.z < 0.02f) continue;   // 너무 작은 조각
                float bottom = bounds.min.y - floorY;
                if (bottom > MaxBottomAboveFloor || bottom < -1f) { high++; continue; }
                if (hasNavMesh)
                {
                    float reach = Mathf.Max(bounds.extents.x, bounds.extents.z) + 1.5f;
                    if (!NavMesh.SamplePosition(new Vector3(bounds.center.x, floorY, bounds.center.z), out var hit, reach, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - floorY) > 1.2f)
                    { away++; continue; }
                }
                var box = go.AddComponent<LootContainer>();
                box.containerId = scene.name + "/" + Hierarchy(t);
                EnsureCollider(go, renderers, bounds);
                EditorUtility.SetDirty(go);
                if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.RecordPrefabInstancePropertyModifications(box);
                added++;
            }

            // 3) 배터리 표 그대로 다시 놓기 (6m 안 상자에 넣음)
            string farming = FarmingItemsSetup.BuildInOpenScene(floor);

            // 4) 층마다 무작위 상자 배터리 1개
            var boxes = Object.FindObjectsByType<LootContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(b => b.gameObject.scene == scene).ToArray();
            foreach (var b in boxes)
                if (b.randomReward != null && b.randomReward.name.StartsWith(RandomBatteryName)) { Object.DestroyImmediate(b.randomReward.gameObject); }
            string random = "무작위 배터리 없음";
            if (boxes.Length > 0)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryPrefabPath);
                var root = new GameObject(RootName).transform;
                var first = boxes.OrderBy(b => b.containerId, System.StringComparer.Ordinal).First();
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                go.name = RandomBatteryName + " (" + floor + "F)";
                go.transform.position = first.transform.position;
                var pickup = go.GetComponent<FpsWorldPickup>();
                pickup.storedInContainer = true; EditorUtility.SetDirty(pickup);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; EditorUtility.SetDirty(r); }
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) { c.enabled = false; EditorUtility.SetDirty(c); }
                foreach (var d in go.GetComponentsInChildren<DetectableItem>(true)) { d.enabled = false; EditorUtility.SetDirty(d); }
                foreach (var b in boxes)
                {
                    b.randomReward = pickup;
                    EditorUtility.SetDirty(b);
                    if (PrefabUtility.IsPartOfPrefabInstance(b)) PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                }
                random = "무작위 배터리 1 (상자 " + boxes.Length + "개 중 하나)";
            }
            if (floor == 2) random += ", 추가 상자 배터리 " + AddSecondFloorCrateBatteries();
            EditorSceneManager.MarkSceneDirty(scene);
            return "상자 새로 " + added + " · 원래 " + kept + " · 높아서 뺌 " + high + " · 바닥 없어 뺌 " + away + " · 지운 예전 물건 " + removedOld + " · " + random + " · " + farming;
        }

        // Two guaranteed extra crate batteries on 2F, independent of player-count gates.
        // Also called by the rebuild pipeline so regeneration preserves the playtest change.
        public static int AddSecondFloorCrateBatteries()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.name != "Stage2_Ship_2f") return 0;
            var boxes = Object.FindObjectsByType<LootContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(b => b.gameObject.scene == scene).ToArray();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryPrefabPath);
            if (prefab == null) throw new System.InvalidOperationException("Battery prefab missing");
            var root = GameObject.Find(RootName);
            if (root == null) root = new GameObject(RootName);
            var targets = new[] { new Vector3(35.5f, 8f, -31.5f), new Vector3(-33.08f, 8f, 25.83f) };
            int added = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                string name = "Extra Crate Battery 2F " + (i + 1);
                if (root.transform.Find(name) != null) continue;
                var target = targets[i];
                var box = boxes.Where(b => b.gameObject.activeInHierarchy && !b.rewards.Any(p => p != null))
                    .OrderBy(b => (b.transform.position - target).sqrMagnitude)
                    .ThenBy(b => b.containerId, System.StringComparer.Ordinal).FirstOrDefault();
                if (box == null) throw new System.InvalidOperationException("No empty crate for extra battery");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                go.name = name;
                go.transform.position = box.transform.position;
                var pickup = go.GetComponent<FpsWorldPickup>();
                pickup.storedInContainer = true;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(r); }
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) { c.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(c); }
                foreach (var d in go.GetComponentsInChildren<DetectableItem>(true)) { d.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(d); }
                PrefabUtility.RecordPrefabInstancePropertyModifications(pickup);
                PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
                box.rewards.Add(pickup);
                EditorUtility.SetDirty(box);
                if (PrefabUtility.IsPartOfPrefabInstance(box)) PrefabUtility.RecordPrefabInstancePropertyModifications(box);
                added++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            return added;
        }

        static void EnsureCollider(GameObject root, Renderer[] renderers, Bounds bounds)
        {
            if (root.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger)) return;
            var col = root.AddComponent<BoxCollider>();
            col.center = root.transform.InverseTransformPoint(bounds.center);
            var s = root.transform.lossyScale;
            col.size = new Vector3(bounds.size.x / Mathf.Max(0.001f, Mathf.Abs(s.x)), bounds.size.y / Mathf.Max(0.001f, Mathf.Abs(s.y)), bounds.size.z / Mathf.Max(0.001f, Mathf.Abs(s.z)));
            EditorUtility.SetDirty(root);
        }

        /// <summary>시험용: 지금 열린 씬의 상자 수 (보상이 있는 것 포함)</summary>
        public static string Summary()
        {
            var boxes = Object.FindObjectsByType<LootContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            return "상자 " + boxes.Length + ", 보상 있는 상자 " + boxes.Count(b => b.rewards.Any(p => p != null)) + ", 무작위 배터리 연결 " + boxes.Count(b => b.randomReward != null);
        }
    }
}
